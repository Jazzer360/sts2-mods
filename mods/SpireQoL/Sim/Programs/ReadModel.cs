namespace SpireQoL.Sim;

/// <summary>
/// What a hook is given (the game's hook parameters, as the simulator has them) and whose model answers it: the values a read model's
/// facts (HookFact) are read from. A struct, passed by reference: a hook call allocates nothing for it.
/// </summary>
internal readonly struct HookArgs
{
    public SimState State { get; init; }
    public int Owner { get; init; }
    /// <summary>The game hook being answered.</summary>
    public HookName Hook { get; init; }
    /// <summary>The card play (BeforeCardPlayed, AfterCardPlayed), else the play in progress.</summary>
    public SimCardPlay? Play { get; init; }
    /// <summary>The card whose enchantment runs (ModelKind.Enchantment: its base.Card), or null.</summary>
    public SimCard? Card { get; init; }
    /// <summary>The card a cost hook is asked about (TryModifyEnergyCostInCombat and its Late pass: SimEngine.HandCost), and its cost so far.</summary>
    public SimCostedCard? Costed { get; init; }
    public int CostSoFar { get; init; }
    /// <summary>A card event and who it happened to (AfterCardEvent).</summary>
    public CardEvent Event { get; init; }
    public int Player { get; init; }
    /// <summary>A power landing (AfterPowerApplied): which, how much, who applied it, on whom, as a debuff.</summary>
    public PowerId Power { get; init; }
    public int PowerAmount { get; init; }
    public int Applier { get; init; }
    public int Target { get; init; }
    /// <summary>
    /// An orb's Passive was given a creature (OrbCmd.Passive at one: Tesla Coil's target, decision #365), held in <see cref="Target"/>; false: none
    /// (TriggerPassive's). A flag beside Target rather than a field of its own, so each run's arguments stay their size.
    /// </summary>
    public bool TargetGiven { get; init; }
    public bool Debuff { get; init; }
    /// <summary>
    /// The power's own Target (PowerModel.Target, what its IsVisible asks) in the received pass: Who.None when it has none; null where it isn't
    /// known (a copy aimed at a teammate, whose aim may be a player of its class's own).
    /// </summary>
    public int? PowerTarget { get; init; }
    /// <summary>The hit a damage-time hook is told of (AfterDamageGiven, AfterDamageReceived).</summary>
    public DamageEvent? Hit { get; init; }
    /// <summary>The card play's count so far (ModifyCardPlayCount: HookFact.PlayCountSoFar).</summary>
    public int PlayCount { get; init; }
    /// <summary>The card's X so far (ModifyXValue's originalValue: HookFact.XSoFar, decision #489), a field of its own since decision #493.</summary>
    public int XSoFar { get; init; }
    /// <summary>The HP the hit would take as an HP-loss pass starts (Hook.ModifyHpLost*'s amount).</summary>
    public decimal HpLost { get; init; }
    /// <summary>The block a gain came to (AfterModifyingBlockAmount's modifiedAmount).</summary>
    public int BlockModified { get; init; }
    /// <summary>The damage or block being worked out (the Modify hooks).</summary>
    public DamageCtx? Damage { get; init; }
    public BlockCtx? Block { get; init; }
    /// <summary>The attack a BeforeAttack or AfterAttack is told of (its AttackCommand: id, attacker, props, card).</summary>
    public AttackInfo? Attack { get; init; }
    /// <summary>The creatures the hook is told (AfterDiedToDoom's: the list a Doom kill killed), HookItems.Told.</summary>
    public int[]? Told { get; init; }
    /// <summary>The change AfterCurrentHpChanged is told (its delta: HookFact.HpChange).</summary>
    public int HpChange { get; init; }
    /// <summary>The death AfterDeath is told was held back (its wasRemovalPrevented: HookFact.RemovalPrevented).</summary>
    public bool RemovalPrevented { get; init; }

    /// <summary>
    /// The answers of the code's tests this hook run has asked (HookTest, by its slot: 0 not yet, 1 held, 2 didn't), for a program that stores to
    /// its own state; null: every test is asked where it's needed.
    /// </summary>
    public int[]? Asked { get; init; }

    /// <summary>What this hook run took back of the amount its model bound to the play (HookFact.TakeBound, UnbindStep); null: it takes none.</summary>
    public int[]? Taken { get; init; }

    /// <summary>
    /// The copy of an instanced power this run is (ReadModel: its id among its owner's copies, from 1); for a card's own hook or command, its copy's place
    /// among the cards acting in its owner's hand (SimPlayer.TurnEndCards, from 1: decision #503); 0 for a model kept as one.
    /// </summary>
    public int Copy { get; init; }

    /// <summary>
    /// For a card's own hook run for every copy of its class in its owner's piles (decision #549: ReadModel.RunPileCopies), the copy this run is, and its
    /// pile; null otherwise.
    /// </summary>
    public SimListedCopy? PileCopy { get; init; }

    /// <summary>The orb a hook is told of (ModifyOrbValue, the trigger count, AfterOrbEvoked), or the orb whose own program runs (Passive, Evoke).</summary>
    public OrbCtx Orb { get; init; }
    /// <summary>The orb whose own program runs, out of its slots (an evoke: OrbCmd removes it first); null: it's at Orb.Index.</summary>
    public SimOrb? Evoked { get; init; }
    /// <summary>The orb value so far (ModifyOrbValue's value), the trigger count so far (ModifyOrbPassiveTriggerCounts').</summary>
    public decimal OrbValue { get; init; }
    public int TriggerCount { get; init; }
    /// <summary>The item of the loop the step is in (HookWho.Each): a player's or an enemy's id.</summary>
    public int Each { get; init; }
    /// <summary>The item of the loop or list around Each's (HookWho.Outer, decision #422).</summary>
    public int Outer { get; init; }
    /// <summary>The hit of the attack in progress being asked (an AttackHits item: its index), whose results HookItems.HitResults goes over.</summary>
    public int AttackHit { get; init; }
    /// <summary>Who broke the block an AfterBlockBroken is told of (Who.None: no one).</summary>
    public int Breaker { get; init; }
    /// <summary>Where the played card goes so far (ModifyCardPlayResultLocation's location; AfterModifyingCardPlayResultLocation's, as it came to).</summary>
    public SimResultLocation Location { get; init; }
    /// <summary>The locals this run kept (LetStep, by its slot); null: it keeps none.</summary>
    public decimal[]? Locals { get; init; }
    /// <summary>Asked of the players' next turn (a payout there: decision #239): the turn number is the next one.</summary>
    public bool NextTurn { get; init; }
    /// <summary>The round of the counter loop whose sum is being worked out (HookSum's term: HookFact.LoopRound, decision #562).</summary>
    public int Round { get; init; }

    /// <summary>The same hook on another branch (its answers so far its own).</summary>
    public HookArgs On(SimState branch) => this with { State = branch, Asked = (int[]?)Asked?.Clone(), Taken = (int[]?)Taken?.Clone(), Locals = (decimal[]?)Locals?.Clone() };
}

/// <summary>
/// A power or a relic modelled from its own code (decision #195): its hooks' programs (ModelSpec, read from the game's code once per class by
/// the adapter) compiled once into delegates, and run where the simulator runs every model's hooks, in the game's listener order. Its
/// commands go through the same engine functions the hand-written models call (SimEngine.ProcBlock, ProcDamageAll, ProcCardEvent,
/// ApplyPower), so a read model logs, branches and merges as they did: what's shown from it is the same.
/// </summary>
public sealed class ReadModel : SimModel
{
    private delegate decimal Evaluate(in HookArgs args);

    /// <summary>One compiled command: the condition its code runs it on (null: always), and what it does on one branch.</summary>
    private sealed record CompiledStep(Evaluate? When, Func<HookArgs, IEnumerable<SimState>> Run)
    {
        /// <summary>It takes its own power off (PowerCmd.Remove(this)): the steps after it read the amount it had (SimState.RemovedByItsHook).</summary>
        public bool RemovesItself { get; init; }
    }

    public ModelSpec Spec { get; }

    public override TabKind? Tab => Spec.Tab;

    /// <summary>Its code upgrades the card played (an UpgradeCardStep): the adapter reads that card's upgraded copy for a replay's later plays.</summary>
    public override bool UpgradesCardInPlay => _upgradesCardInPlay;
    private readonly bool _upgradesCardInPlay;

    /// <summary>Its code asks the attack's results (a HookFactValue of AttackResultOn or AttackUnblockedOn: decision #421).</summary>
    public override bool ReadsAttackResults => (_readsAttackResults ??= new(ReadsAttackHits || Spec.Values().OfType<HookFactValue>().Any(fact => fact.Fact is HookFact.AttackResultOn or HookFact.AttackUnblockedOn))).Value;
    private Kept<bool>? _readsAttackResults;

    /// <summary>Its code asks each hit's results (decision #422: a list over HookItems.AttackHits or HitResults, HookFact.HitUnblockedOn).</summary>
    public override bool ReadsAttackHits => (_readsAttackHits ??= new(Spec.Values().Any(value => value is HookCount { Over: HookItems.AttackHits or HookItems.HitResults }
        or HookFirst { Over: HookItems.AttackHits or HookItems.HitResults } or HookFactValue { Fact: HookFact.HitUnblockedOn })
        || Spec.Steps().Any(step => step is ForEachStep { Over: HookItems.AttackHits or HookItems.HitResults }))).Value;
    private Kept<bool>? _readsAttackHits;

    /// <summary>
    /// Its damage and block terms' code (decision #679) reads only constants, its own numbers and fields, and facts a set of plays in any order keeps
    /// (<see cref="KeptFacts"/>): no count of the fight's log, no list, no HP or block. Its own fields can't change during such plays, as none of its
    /// other hooks that run then may be overridden (SimEngine.ListenersBlindToOrder). Worked out once, on whichever thread asks first (the same answer).
    /// </summary>
    public override bool TermsReadOnlyWhatPlaysKeep => (_termsReadOnlyWhatPlaysKeep ??= new(Spec.Unread == null
        && (Spec with { Hooks = Spec.Hooks.Where(program => SimEngine.TermHooks.Contains(SimHookOf(program.Hook))).ToList(), Commands = null, Payouts = null, OrbValues = null })
            .Values().All(value => value switch
            {
                HookConstant or HookVar or HookField or HookLocal or HookMath or HookNot or HookTest or HookWays or HookBound => true,
                HookFactValue fact => KeptFacts.Contains(fact.Fact),
                _ => false,
            }))).Value;
    private Kept<bool>? _termsReadOnlyWhatPlaysKeep;

    /// <summary>
    /// The facts no play of a set in any order changes (decision #679): the power amounts on the creatures and who they are (no such play applies a
    /// power, and a kill sends the set back to every order), the damage's or block's own card, props, dealer and target, whether its card is being
    /// played (SourceInPlay: its own card play's, decision #681), the turn and the fight.
    /// </summary>
    internal static readonly IReadOnlySet<HookFact> KeptFacts = new HashSet<HookFact>
    {
        HookFact.Amount, HookFact.PlayIsOwners, HookFact.CardType, HookFact.CardEthereal, HookFact.CardDupe, HookFact.CardUpgradable, HookFact.CardAffliction,
        HookFact.CardTag, HookFact.CardEnergy, HookFact.CardIs, HookFact.OwnersTurn, HookFact.ApplierIsOwner, HookFact.PowerIs, HookFact.PowerIsThis,
        HookFact.PowerAmount, HookFact.PowerIsDebuff, HookFact.PowerOnEnemy, HookFact.DealerIsOwner, HookFact.DealerIsOwnersPet, HookFact.TargetIsOwner,
        HookFact.PoweredAttack, HookFact.PoweredBlock, HookFact.CardOrMonsterMove, HookFact.FromCard, HookFact.CardIsOwners, HookFact.TurnNumber,
        HookFact.RoundNumber, HookFact.HasApplier, HookFact.ApplierIsPlayer, HookFact.CreatureThere, HookFact.CreatureIsPlayer, HookFact.CreatureIsMonster, HookFact.CreatureHasPower,
        HookFact.CreatureHasRelic, HookFact.CreaturePowerAmount, HookFact.SameCreature, HookFact.SameSide, HookFact.CreatureOnPlayersSide,
        HookFact.SourceCardIs, HookFact.SourceCardTag, HookFact.PropsHave, HookFact.CreatureId, HookFact.CreatureIsPet, HookFact.PlayerCount,
        HookFact.EncounterScaling, HookFact.CardGainsBlock, HookFact.CardEnchanted, HookFact.EnchantmentGainsBlock, HookFact.CreatureMonsterIs,
        HookFact.CardCostsX, HookFact.CardStarCostX, HookFact.CardUpgraded, HookFact.SourceCardVar, HookFact.SourceInPlay,
    };

    /// <summary>The state its damage terms read (its Modify hooks' returns' fields: Slow's SlowAmount): a play that changes it acts on that play.</summary>
    private readonly HashSet<string> _termFields;

    /// <summary>
    /// Crossed by whose side its effect helps (decision #198): a play anyone makes setting off something that helps its owner (ModelSpec.HelpsOwner)
    /// is a warning only on an enemy, your play helping the other side; a teammate's (Sneaky's block on your Attack) helps yours. A play setting
    /// off something that hurts its owner (ModelSpec.HurtsOwner: Tender's debuffs on you) is a warning on a player, your side (decision #204).
    /// </summary>
    public override bool HarmfulFor(int owner) => Spec.HurtsPlayOwner || (Who.IsEnemy(owner) ? Spec.HelpsOwner : Spec.HurtsOwner);

    /// <summary>
    /// The enemies' turn's end or start reaches its hook for this owner unless every step there waits on its owner taking part (participants.Contains(base.Owner),
    /// HookFact.TakesPart) and its owner is of the players' side, or nothing is paid there (decision #239's payouts are asked as the hook starts). Nor
    /// where every step and every payout's condition there waits on its owner taking part or on a field of its own that's unset in <paramref name="state"/>
    /// (decision #635: Orichalcum's BeforeSideTurnEnd on its ShouldTrigger, which only its owner's own turn's end sets): no step runs, so none sets it.
    /// </summary>
    public override bool MayActOnTheEnemiesSide(SimState state, string hook, int owner)
    {
        if (!Overrides(hook)) return false;
        if (Who.IsEnemy(owner)) return true;
        if (!EnumNames.TryParse<HookName>(hook, out var name)) return true;
        var program = Spec.Of(name);
        if (program == null) return true;
        if (!_paidWhere.ContainsKey(name) && (AllWaitOnTakingPart(program.Steps) || name == HookName.AfterBlockCleared && AllWaitOnItsOwnerTold(program.Steps))) return false;
        return _fieldGates[(int)name] is not { } gates || !AllUnset(state, owner, gates);
    }

    /// <summary>
    /// For each hook of a relic's or a one-instance power's, the own fields one of which every step and every payout's condition there waits on being set (or
    /// on its owner taking part): their keys and where each starts (decision #635); null for a hook with any other step, or a model of another kind.
    /// </summary>
    private readonly (string Key, decimal Canonical)[]?[] _fieldGates = new (string, decimal)[]?[Enum.GetValues<HookName>().Length];

    private (string Key, decimal Canonical)[]? FieldGatesOf(HookName hook, IReadOnlyList<Payout>? payouts)
    {
        // A card's, an orb's or an enchantment's field is its copy's, and a power with copies keeps each copy's apart: only one instance's own here.
        if (Spec.Kind is not (ModelKind.Relic or ModelKind.Power) || HasCopies) return null;
        var program = Spec.Of(hook);
        if (program == null) return null;
        var gates = new List<HookField>();
        var conditions = program.Steps.Select(step => step.When)
            .Concat(payouts?.Where(payout => payout.Hook == hook.ToString() && !payout.NextTurn && !payout.ExtraTurn).Select(payout => (HookValue?)payout.Condition) ?? Array.Empty<HookValue?>());
        foreach (var when in conditions)
        {
            if (WaitsOnTakingPart(when)) continue;
            var field = FieldSetOf(when);
            if (field == null) return null;
            if (!gates.Contains(field)) gates.Add(field);
        }
        return gates.Count == 0 ? null : gates.Select(field => (FieldKey(field.Field), field.Canonical)).ToArray();
    }

    /// <summary>A condition that holds only while a plain field of its own is set (field != 0, or the field itself), one side of an And included; null otherwise.</summary>
    private static HookField? FieldSetOf(HookValue? when) => when switch
    {
        HookTest test => FieldSetOf(test.Test),
        HookBound bound => FieldSetOf(bound.Value),
        HookField field when IsPlainField(field) => field,
        HookMath { Operation: HookOperation.NotEqual, Left: HookField field, Right: HookConstant { Value: 0m } } when IsPlainField(field) => field,
        HookMath { Operation: HookOperation.NotEqual, Left: HookConstant { Value: 0m }, Right: HookField field } when IsPlainField(field) => field,
        HookMath { Operation: HookOperation.And } both => FieldSetOf(both.Left) ?? FieldSetOf(both.Right),
        _ => null,
    };

    /// <summary>A field of its own state alone: not one of its values kept as state, nor a test of the board.</summary>
    private static bool IsPlainField(HookField field) =>
        !field.Field.StartsWith(HookField.VarPrefix, StringComparison.Ordinal) && !field.Field.StartsWith(HookField.BoardPrefix, StringComparison.Ordinal);

    /// <summary>Every one of the fields is unset for its owner in the state (as a HookField reads it: its stored value, or where it starts).</summary>
    private static bool AllUnset(SimState state, int owner, (string Key, decimal Canonical)[] gates)
    {
        var fields = SimEngine.FieldsOf(state, owner);
        foreach (var (key, canonical) in gates)
            if ((fields.Has(key) ? fields[key] : canonical) != 0m) return false;
        return true;
    }

    /// <summary>
    /// Every step of an AfterBlockCleared waits on the creature told being its owner (creature == base.Owner: decision #567), which, for an owner of the
    /// players' side, never holds as the enemies' side's turn starts (the creatures told are theirs).
    /// </summary>
    private static bool AllWaitOnItsOwnerTold(IReadOnlyList<HookStep> steps)
    {
        for (var i = 0; i < steps.Count; i++) if (!WaitsOnItsOwnerTold(steps[i].When)) return false;
        return true;
    }

    private static bool WaitsOnItsOwnerTold(HookValue? when) => when switch
    {
        HookTest test => WaitsOnItsOwnerTold(test.Test),
        HookBound bound => WaitsOnItsOwnerTold(bound.Value),
        HookFactValue { Fact: HookFact.SameCreature, Creature: { Who: HookWho.Asked, PetOwner: false }, Other: { Who: HookWho.Owner, PetOwner: false } } => true,
        HookFactValue { Fact: HookFact.SameCreature, Creature: { Who: HookWho.Owner, PetOwner: false }, Other: { Who: HookWho.Asked, PetOwner: false } } => true,
        HookMath { Operation: HookOperation.And } both => WaitsOnItsOwnerTold(both.Left) || WaitsOnItsOwnerTold(both.Right),
        _ => false,
    };

    /// <summary>Every step waits on its owner taking part (a loop: asked for every listener as the enemies' side's turn ends or starts, decision #543).</summary>
    private static bool AllWaitOnTakingPart(IReadOnlyList<HookStep> steps)
    {
        for (var i = 0; i < steps.Count; i++) if (!WaitsOnTakingPart(steps[i].When)) return false;
        return true;
    }

    /// <summary>A step's condition holds only while its owner takes part: TakesPart itself, or one side of an And that does.</summary>
    private static bool WaitsOnTakingPart(HookValue? when) => when switch
    {
        HookTest test => WaitsOnTakingPart(test.Test),
        HookBound bound => WaitsOnTakingPart(bound.Value),
        HookFactValue { Fact: HookFact.TakesPart } => true,
        HookMath { Operation: HookOperation.And } both => WaitsOnTakingPart(both.Left) || WaitsOnTakingPart(both.Right),
        _ => false,
    };

    // ---- payouts (decision #239)

    /// <summary>
    /// Its payouts decided where they're paid, by their hook: each condition, asked as the engine runs the hook, and what it pays there (its giving
    /// command's amount, worked out as the hook starts: Cloak Clasp's block per card in hand; 1 for a command with no amount: decision #244).
    /// </summary>
    private readonly Dictionary<HookName, (Evaluate Condition, Evaluate Amount)[]> _paidWhere = new();

    /// <summary>
    /// Its payouts of the players' next turn's start judged on the turn's outcome (decision #483: Payout.AtTheTurnsEnd), each condition as it stands as
    /// the players' turn is over, what it pays, and its hook (for the turn number it asks: the next one).
    /// </summary>
    private readonly (Evaluate Condition, Evaluate Amount, HookName? Hook)[] _paidNextTurn = Array.Empty<(Evaluate, Evaluate, HookName?)>();

    /// <summary>Its ShouldTakeExtraTurn pass gives its owner an extra turn, a bonus judged on the turn's outcome (decision #483: Payout.ExtraTurn, Pael's Eye's).</summary>
    private readonly bool _paysExtraTurn;

    /// <summary>Its ShouldTakeExtraTurn pass reads the fight's card plays (HookHistory: Pael's Eye's AnyCardsPlayedThisTurn).</summary>
    public override bool ExtraTurnAsksPlays { get; }

    /// <summary>
    /// It has a bonus the players' next turn's start pays (or an extra turn) judged on the turn's outcome (decision #483): the engine asks it as the
    /// players' turn is over (SimEngine.NextTurnPayouts, PaidNextTurn), and its tab compares that with ending the turn now (PaidWhere).
    /// </summary>
    public bool PaysNextTurn => _paidNextTurn.Length > 0 || _paysExtraTurn;

    /// <summary>It has a bonus a hook of the players' next turn's start pays (not an extra turn): the forecast check holds it to its flash as that turn starts.</summary>
    public bool PaysAsTheNextTurnStarts => _paidNextTurn.Length > 0;

    /// <summary>
    /// Its bonuses of the players' next turn judged on the turn's outcome (decision #483), as the players' turn is over in <paramref name="state"/>: kept
    /// in the branch (SimState.Payouts, its source's key) where one is paid, with what it pays: an extra turn where the engine's ask gave its owner one
    /// from it (SimPlayer.ExtraTurnFrom), else the first payout whose condition holds, asked of the next turn (its turn number the next one).
    /// </summary>
    public void PaidNextTurn(SimState state, int owner)
    {
        var key = PaidKey(owner);
        if (_paysExtraTurn && state.Player(owner)?.ExtraTurnFrom == Name)
        {
            state.Payouts = state.Payouts.With(key, 1, data: 1);
            return;
        }
        foreach (var (condition, amount, hook) in _paidNextTurn)
        {
            var args = new HookArgs { State = state, Owner = owner, Player = owner, Hook = hook ?? default, NextTurn = true };
            if (condition(in args) == 0m) continue;
            state.Payouts = state.Payouts.With(key, 1, data: (int)amount(in args));
            return;
        }
    }

    /// <summary>
    /// Its AfterDeath gives each player on its owner's side (a loop over them, a command to each: Compost's energy), not its owner alone: a teammate's
    /// reward is yours too.
    /// </summary>
    private bool RewardsItsSide => Spec.Of(HookName.AfterDeath) is { } death
        && new ModelSpec(Name, Spec.Kind, new[] { death }).Steps().OfType<ForEachStep>().Any(each => each.Over is HookItems.Teammates or HookItems.Players
            && each.Steps.Any(step => step is GainEnergyStep { To: HookTarget.Each } or GainBlockStep { To: HookTarget.Each }));

    /// <summary>
    /// It has a payout decided where it's paid (Parrying Shield's block as your turn ends): its tab is about the end of your turn, never set off
    /// during the play (the play check leaves it to the forecast check).
    /// </summary>
    public bool PaysWhereItsDecided => _paidWhere.Count > 0 || PaysNextTurn;

    /// <summary>
    /// The amount its payout waits for, a countdown's last tick (decision #248: The Bomb's BeforeSideTurnEnd deals its Damage at Amount &lt;= 1, and
    /// decrements before): the constant its code's first giving command's condition holds its amount at or under; null when it has none.
    /// </summary>
    public int? CountdownAt { get; }

    private static int? CountdownOf(ModelSpec spec)
    {
        static int? AtMost(HookValue? value) => value switch
        {
            HookMath { Operation: HookOperation.LessOrEqual, Left: HookFactValue { Fact: HookFact.Amount }, Right: HookConstant constant } => (int)constant.Value,
            HookMath math => AtMost(math.Left) ?? AtMost(math.Right),
            HookTest test => AtMost(test.Test),
            HookBound bound => AtMost(bound.Value),
            _ => null,
        };
        foreach (var step in spec.Steps())
            if (step is DamageStep or GainBlockStep or GainEnergyStep or DrawStep && AtMost(step.When) is { } at) return at;
        return null;
    }

    /// <summary>The key its payouts are kept under in a branch (SimState.Payouts): its source's log key.</summary>
    private string PaidKey(int owner) => SimKeys.Logged(Name, Who.KindOf(owner) == CreatureKind.You ? null : owner);

    private readonly CompiledStep[]?[] _steps = new CompiledStep[]?[Enum.GetValues<HookName>().Length];
    /// <summary>The hooks whose program stores to the model's own state: their tests are asked once a run (HookTest).</summary>
    private readonly bool[] _asksOnce = new bool[Enum.GetValues<HookName>().Length];
    /// <summary>Each test place's slot in HookArgs.Asked.</summary>
    private readonly Dictionary<string, int> _testSlots = new(StringComparer.Ordinal);
    private readonly Evaluate?[] _returns = new Evaluate?[Enum.GetValues<HookName>().Length];

    /// <summary>Each Try hook's answer (HookProgram.Modifies: TryModifyPowerAmountReceived's, the cost passes'): 1 when its out value is the result.</summary>
    private readonly Evaluate?[] _modifies = new Evaluate?[Enum.GetValues<HookName>().Length];

    /// <summary>The hooks whose program takes back what the model bound to the play: each run gets a slot for it (HookArgs.Taken).</summary>
    private readonly bool[] _takes = new bool[Enum.GetValues<HookName>().Length];

    /// <summary>A card's hooks that read its copy's own facts (decision #503: ModelSpec.ReadsTheCopy): run once for each copy in its owner's hand.</summary>
    private readonly bool[] _perCopyInHand = new bool[Enum.GetValues<HookName>().Length];

    /// <summary>
    /// A card's hooks whose copy's own facts are its pile and its move to its owner's hand (decision #549: ModelSpec.FollowedByPile): run once for each copy
    /// of its class in its owner's piles, wherever it is (RunPileCopies).
    /// </summary>
    private readonly bool[] _perCopyPile = new bool[Enum.GetValues<HookName>().Length];

    /// <summary>
    /// A card class some hook of which runs for each copy wherever it is (decision #549): the adapter names its class on its profiles in its owner's draw and
    /// discard piles (SimDrawCard.Listens) and holds its copies in their hand, exhaust and play piles (SimPlayer.Copies), and the engine follows them there.
    /// </summary>
    public bool FollowsCopies { get; }

    /// <summary>
    /// A card class whose own hook plays a copy of it, run for each copy wherever it is (decision #553: Howl from Beyond's CardCmd.AutoPlay of itself from its owner's
    /// exhaust pile): the adapter builds that play on every profile of it (SimDrawCard.PlaysItself), for a copy wherever it is by then.
    /// </summary>
    public bool PlaysItself { get; }

    /// <summary>Its applications are copies, each with its own amount, state and applier (ModelSpec.Copies): each runs its hooks on its own.</summary>
    public bool HasCopies { get; }

    public override bool Instanced => Spec.Copies == PowerCopies.EachApplication;

    /// <summary>
    /// A card's own hooks read from its code (decision #500): a listener from its owner's piles. One that overrides no hook (Bad Luck: only its OnTurnEndInHand,
    /// decision #505) hears nothing, so it isn't one.
    /// </summary>
    public override bool ListensAsACard => Spec.Kind == ModelKind.Card && Spec.Hooks.Count > 0 || ListensAsAnEnchantment;

    /// <summary>
    /// An enchantment with a program the engine runs as a listener (decision #725: HookReader.EnchantmentListens, Slither's AfterCardDrawn): it listens from its
    /// card's place in its owner's piles (SimPlayer.Cards, by its class's name), as a card class does. Its OnPlay and AfterCardPlayed run on its card's plays
    /// alone (SimEngine.RunEnchantment), never as a listener's.
    /// </summary>
    public bool ListensAsAnEnchantment => Spec.Kind == ModelKind.Enchantment && Spec.Hooks.Any(program => program.Hook is HookName.AfterCardDrawn);

    /// <summary>
    /// What it does as a listener is only a roll of its card's cost as it's drawn (decision #725: Slither's RollDrawnCostStep, with its flash): nothing a
    /// simulation reads of it but where its card's cost is read, so a drawn profile carries it only there (SimAdapter's profile).
    /// </summary>
    public bool OnlyRollsItsDrawnCost => ListensAsAnEnchantment && Spec.Hooks.Where(program => program.Hook is HookName.AfterCardDrawn)
        .All(program => program.Steps.All(step => step is RollDrawnCostStep or FlashStep));

    /// <summary>
    /// A card's hook asks whether a card event's card is this one (HookFact.EventIsThisCard: Void's energy as it's drawn), so a drawn profile names the class it
    /// listens as (SimDrawCard.Listens); a card whose hooks never ask (one unknown where it acts: decision #515) keeps its profile with its like. An arrow knocked
    /// loose asks the play in progress's card (decision #529: Epic Retrieval's), not a drawn one: that hook's ask splits no profile.
    /// </summary>
    public bool AsksItsCard => (_asksItsCard ??= new((Spec with { Hooks = Spec.Hooks.Where(program => program.Hook != HookName.AfterArrowDislodged).ToList() })
        .Values().Any(value => value is HookFactValue { Fact: HookFact.EventIsThisCard }))).Value;

    private Kept<bool>? _asksItsCard;

    /// <summary>
    /// The value of its own a card's OnTurnEndInHand deals (decision #505: Bad Luck's HpLoss, Burn's Damage: ModelSpec.InHandValueOf), which each copy in its
    /// owner's hand carries as its TurnEndCard's Amount, read live from that copy (its BaseValue, what CreatureCmd.Damage is given); null where it deals
    /// none (Regret's count is a field of its own).
    /// </summary>
    public string? InHandValue { get; }

    public ReadModel(ModelSpec spec) : this(spec, matches: null)
    {
    }

    /// <summary>
    /// A read model that writes, as it's made, what each of its matches of one value with another decided (decision #778: a payout's step, the steps on one
    /// condition that log one firing, its low-HP bound): the catalog tests' check that a spec read live and one loaded from the read models' file match alike.
    /// </summary>
    internal ReadModel(ModelSpec spec, List<string>? matches) : base(spec.Name, spec.Hooks.Select(program => SimHookOf(program.Hook))
        .Append(spec.Outcome != null || spec.Payouts?.Count > 0 ? nameof(OutcomeTab) : "")
        // A payout decided where it's paid runs in its hook; one of the next turn's start, or an extra turn, is asked as the players' turn is over.
        .Concat(spec.Payouts?.Where(payout => !payout.NextTurn && !payout.ExtraTurn && EnumNames.TryParse<HookName>(payout.Hook, out _))
            .Select(payout => SimHookOf(EnumNames.Parse<HookName>(payout.Hook))) ?? Array.Empty<string>())
        .Where(hook => hook.Length > 0).Distinct())
    {
        _matches = matches;
        Spec = spec;
        InHandValue = ModelSpec.InHandValueOf(spec);
        HasCopies = spec.Kind == ModelKind.Power && spec.Copies != PowerCopies.One;
        _copyPrefix = spec.Name + "@";
        _upgradesCardInPlay = spec.Steps().Any(step => step is UpgradeCardStep);
        CountdownAt = CountdownOf(spec);
        _termFields = ModelSpec.TermFieldsOfAPlay(spec.Hooks);
        foreach (var test in spec.Values().OfType<HookTest>()) _testSlots.TryAdd(test.At, _testSlots.Count);
        // Each binding compiled once, before what reads it (decision #777: each table in the order its bindings are first read).
        foreach (var program in spec.Hooks)
            if (program.Bound is { Count: > 0 } bound)
                foreach (var binding in bound) (_bindings ??= new Dictionary<HookBinding, Evaluate>(ReferenceEqualityComparer.Instance))[binding] = Compile(binding.Value);
        foreach (var let in spec.Steps().OfType<LetStep>()) _localSlots.TryAdd(let.Name, _localSlots.Count);
        ExtraTurnAsksPlays = spec.Hooks.Any(program => program.Hook is HookName.ShouldTakeExtraTurnEarly or HookName.ShouldTakeExtraTurn && ModelSpec.ValuesIn(program.Returns).OfType<HookHistory>().Any());
        foreach (var payout in spec.Payouts ?? Array.Empty<Payout>())
        {
            HookName? hook = EnumNames.TryParse<HookName>(payout.Hook, out var parsed) ? parsed : null;
            if (payout.ExtraTurn) _paysExtraTurn = true;
            else if (payout.NextTurn && payout.AtTheTurnsEnd is { } atTheTurnsEnd)
                _paidNextTurn = _paidNextTurn.Append((Compile(atTheTurnsEnd), Compile(payout.Amount ?? new HookConstant(1m)), hook)).ToArray();
            else if (hook is { } paidIn && !payout.NextTurn)
                _paidWhere[paidIn] = (_paidWhere.TryGetValue(paidIn, out var those) ? those : Array.Empty<(Evaluate, Evaluate)>())
                    .Append((Compile(payout.Condition), Compile(PaidAmount(spec, paidIn, payout.Condition, matches)))).ToArray();
            else throw new InvalidOperationException($"{Name}: a payout in {payout.Hook} that can't be judged from a simulation");
        }
        foreach (var program in spec.Hooks) _fieldGates[(int)program.Hook] = FieldGatesOf(program.Hook, spec.Payouts);
        if (spec.Kind == ModelKind.Orb)
        {
            OrbKind = spec.Orb ?? throw new InvalidOperationException($"{spec.Name}: an orb with no kind");
            _orbAliases = spec.OrbAliases ?? new Dictionary<string, string>();
            _orbStarts = spec.Starts ?? new Dictionary<string, decimal>();
            // In the getters' order of dependence: an EvokeVal may read PassiveVal (Glass's PassiveVal * 2), so PassiveVal first.
            _orbValues = (spec.OrbValues ?? new Dictionary<string, HookValue>()).OrderBy(pair => pair.Key == "PassiveVal" ? 0 : 1).ThenBy(pair => pair.Key, StringComparer.Ordinal)
                .Select(pair => (pair.Key, Compile(pair.Value))).ToArray();
            foreach (var (field, start) in _orbStarts.OrderBy(pair => pair.Key, StringComparer.Ordinal))
            {
                if (_orbAliases.TryGetValue(field, out var property)) _startValues = _startValues.Append((property, (int)start)).ToArray();
                else _startFields = _startFields.With(field, (int)start);
            }
        }
        foreach (var program in spec.Hooks)
        {
            var one = new ModelSpec(spec.Name, spec.Kind, new[] { program });
            // A take of what it bound is a test with an effect: asked once a run, as a store's tests are.
            _takes[(int)program.Hook] = one.Steps().Any(step => step is UnbindStep) || one.Values().Any(value => value is HookFactValue { Fact: HookFact.TakeBound or HookFact.BoundTaken });
            // A test that guards more than one step is asked once too: the game asks it once at its branch, though the first step it guards
            // changes what it tests (if (Block == 0) { GainBlock; GainEnergy }). One that guards a single step can't tell.
            // A number added to a set it keeps is a test with an effect too (decision #763: Lullaby's paidCompletions.Add, tested).
            _asksOnce[(int)program.Hook] = one.Steps().Any(step => step is StoreFieldStep) || _takes[(int)program.Hook] || GuardsSeveral(one)
                || one.Values().Any(value => value is HookKeptAdd);
            // A Modify hook's stores as it works out its value (decision #269) are run where a block gain's terms are worked out (CalcBlock, once a gain), by a
            // model kept as one; a damage's terms are asked for intents and previews too, where a store would run again.
            // ShouldDraw's steps are the flash its code makes as it says no, run where it stops a draw (AfterPreventingDraw, decision #702), never as it answers.
            if (program.Returns != null && program.Steps.Count > 0 && program.Hook != HookName.ShouldDraw
                && (HasCopies || program.Steps.Any(step => step is not StoreFieldStep) || program.Hook is not (HookName.ModifyBlockAdditive or HookName.ModifyBlockMultiplicative)))
                throw new InvalidOperationException($"{Name}: {program.Hook} changes its state as it works out its value, which the engine doesn't run there");
            if (program.Returns != null) _returns[(int)program.Hook] = Compile(program.Returns);
            if (program.Modifies != null) _modifies[(int)program.Hook] = Compile(program.Modifies);
            _steps[(int)program.Hook] = CompileSteps(program.Steps, new List<HookStep>(), firstRound: true, program.Hook);
            _perCopyPile[(int)program.Hook] = spec.Kind == ModelKind.Card && ModelSpec.FollowedByPile(program);
            _perCopyInHand[(int)program.Hook] = spec.Kind == ModelKind.Card && ModelSpec.ReadsTheCopy(program) && !_perCopyPile[(int)program.Hook];
            FollowsCopies |= _perCopyPile[(int)program.Hook];
            PlaysItself |= _perCopyPile[(int)program.Hook] && new ModelSpec(spec.Name, spec.Kind, new[] { program }).Steps().Any(step => step is AutoPlayItselfStep);
        }
        _perCopyPileHooks = spec.Hooks.Where(program => _perCopyPile[(int)program.Hook]).Select(program => SimHookOf(program.Hook)).ToArray();
        foreach (var (question, test) in spec.Tests ?? new Dictionary<string, HookValue>()) _tests[question] = Compile(test);
        foreach (var (method, number) in spec.Numbers ?? new Dictionary<string, HookValue>()) _numbers[method] = Compile(number);
        foreach (var command in spec.Commands ?? Array.Empty<CommandProgram>())
        {
            var one = new ModelSpec(spec.Name, spec.Kind, new[] { new HookProgram(HookName.OwnCommand, command.Steps) });
            _commands[command.Method] = (CompileSteps(command.Steps, new List<HookStep>(), firstRound: true), one.Steps().Any(step => step is StoreFieldStep) || GuardsSeveral(one));
        }
        matches?.Add($"low-HP bound: {(HookOutcomes.LowHpBound(spec.Hooks) is { } lowHp ? HookBindings.Key(lowHp) : "none")}");
    }

    /// <summary>Where it writes what its matches decided (the catalog tests' read model only: null in play).</summary>
    private readonly List<string>? _matches;

    /// <summary>
    /// A power class's amount as PowerCmd.Apply scales a new one on an enemy for the players (PowerRule.ScaledForPlayers: decision #234), compiled
    /// once: the state and the amount given, the scaled amount (before PowerModel.ApplyInternal's whole-number cast).
    /// </summary>
    internal static Func<SimState, int, decimal> CompileScaling(string power, HookValue scaled)
    {
        var evaluate = new ReadModel(new ModelSpec(power, ModelKind.Power, Array.Empty<HookProgram>())).Compile(scaled);
        return (state, amount) =>
        {
            var args = new HookArgs { State = state, Owner = Who.None, PowerAmount = amount };
            return evaluate(in args);
        };
    }

    // ---- an orb's own programs (ModelKind.Orb: decision #214)

    /// <summary>The orb kind this is the program of (ModelKind.Orb).</summary>
    public OrbKind OrbKind { get; }

    private readonly IReadOnlyDictionary<string, string> _orbAliases = new Dictionary<string, string>();
    private readonly (string Property, Evaluate Value)[] _orbValues = Array.Empty<(string, Evaluate)>();
    private readonly IReadOnlyDictionary<string, decimal> _orbStarts = new Dictionary<string, decimal>();

    /// <summary>When its passive goes off: as its owner's turn ends (OrbQueue.BeforeTurnEnd) or as their next turn starts (OrbQueue.AfterTurnStart).</summary>
    public OrbTrigger? PassiveAt => Spec.PassiveAt;

    /// <summary>A new orb of this kind for <paramref name="player"/> (OrbCmd.Channel's ToMutable): its fields as they start, its values worked out.</summary>
    public SimOrb NewOrb(SimState state, int player)
    {
        var orb = new SimOrb { Kind = OrbKind, Fields = _startFields };
        foreach (var (property, start) in _startValues) SetOrbProperty(orb, property, start);
        ValuesAgain(state, player, index: -1, orb);
        return orb;
    }

    /// <summary>A new orb's own fields (its constructor's), and the values that are fields (Dark's EvokeVal, _evokeVal at 6): made once.</summary>
    private readonly NamedCounts _startFields = NamedCounts.Empty;
    private readonly (string Property, int Start)[] _startValues = Array.Empty<(string, int)>();

    /// <summary>
    /// An orb's values worked out again from its getters' code (ModelSpec.OrbValues: Hook.ModifyOrbValue on its base), as the game's getters work
    /// them out each time they're read: after a store to its own fields, a change to what the pipeline reads (Focus), as it's channelled.
    /// </summary>
    public void ValuesAgain(SimState state, int player, int index, SimOrb orb)
    {
        if (_orbValues.Length == 0) return;
        var args = new HookArgs { State = state, Owner = player, Orb = new OrbCtx(player, index, OrbKind), Evoked = orb };
        foreach (var (property, value) in _orbValues) SetOrbProperty(orb, property, (int)value(in args));
    }

    private static void SetOrbProperty(SimOrb orb, string property, int value)
    {
        if (property == "PassiveVal") orb.Passive = value;
        else if (property == "EvokeVal") orb.Evoke = value;
    }

    private static int OrbProperty(SimOrb orb, string property) => property == "PassiveVal" ? orb.Passive : property == "EvokeVal" ? orb.Evoke : 0;

    /// <summary>
    /// One of the orb's own programs (its Passive, as TriggerPassive runs it once per trigger; its Evoke, as OrbCmd runs it on the orb taken out of
    /// its slots), on the state given: <paramref name="index"/> its slot, or -1 with <paramref name="evoked"/> the orb out of them.
    /// </summary>
    public IEnumerable<SimState> RunOrb(HookName hook, SimState state, int player, int index, SimOrb? evoked, int? given = null)
    {
        var steps = _steps[(int)hook];
        if (steps == null) return One(state);
        var args = new HookArgs
        {
            State = state, Owner = player, Hook = hook, Play = state.CurrentPlay, Orb = new OrbCtx(player, index, OrbKind), Evoked = evoked, Target = given ?? 0, TargetGiven = given != null,
            Asked = _asksOnce[(int)hook] ? new int[_testSlots.Count] : null, Locals = _localSlots.Count > 0 ? new decimal[_localSlots.Count] : null,
        };
        return RunSteps(steps, args);
    }

    // ---- an enchantment's own programs (ModelKind.Enchantment: decision #217)

    /// <summary>It has a program for the hook (an enchantment's OnPlay, its AfterCardPlayed).</summary>
    public bool Runs(HookName hook) => _steps[(int)hook] != null;

    /// <summary>
    /// One of the enchantment's programs on its own card's play (its OnPlay after the play's own effects, its AfterCardPlayed after the play's
    /// listeners: SimEngine.RunCardPlay), on the state given; its owner the card's.
    /// </summary>
    public IEnumerable<SimState> RunEnchantment(HookName hook, SimState state, SimCardPlay play)
    {
        var steps = _steps[(int)hook];
        if (steps == null) return One(state);
        return RunSteps(steps, new HookArgs
        {
            State = state, Owner = play.Owner, Hook = hook, Play = play, Card = play.Card,
            Asked = _asksOnce[(int)hook] ? new int[_testSlots.Count] : null, Locals = _localSlots.Count > 0 ? new decimal[_localSlots.Count] : null,
        });
    }

    /// <summary>
    /// The cards an enchantment's OnPlay draws for its card as it is now (Swift's Amount while it's on), its draws whose conditions hold on the
    /// card's own state: for a count outside a simulation (the Return tags' hand size). Its program's top-level draws only; 0 for any other model.
    /// </summary>
    public int DrawsOnPlay(SimCard card)
    {
        if (Spec.Kind != ModelKind.Enchantment || card.Enchantment == null) return 0;
        var draws = _drawsOnPlay ??= (Spec.Of(HookName.OnPlay)?.Steps ?? Array.Empty<HookStep>()).OfType<DrawStep>()
            .Select(draw => (When: draw.When == null ? null : Compile(draw.When), Count: Compile(draw.Count))).ToArray();
        if (draws.Length == 0) return 0;
        var args = new HookArgs { State = Unchanged, Owner = Who.You, Hook = HookName.OnPlay, Card = card };
        var total = 0;
        foreach (var (when, count) in draws)
            if (when == null || when(in args) != 0m) total += Math.Max(0, (int)count(in args));
        return total;
    }

    /// <summary>An enchantment's OnPlay draws, compiled once (DrawsOnPlay).</summary>
    private (Evaluate? When, Evaluate Count)[]? _drawsOnPlay;

    /// <summary>A state nothing changes, for a program's values asked outside a simulation (DrawsOnPlay: its card's own state is the card's).</summary>
    private static readonly SimState Unchanged = new();

    /// <summary>The enchantment's own field's key among its owner's: "Model#card.Field", its card's own (two cards with one enchantment keep apart).</summary>
    private string EnchantmentFieldKey(in HookArgs args, string field) =>
        _enchantmentKeys.GetOrAdd((args.Card?.HandId ?? 0, field), static (key, name) => name + "#" + key.Card.ToString(System.Globalization.CultureInfo.InvariantCulture) + "." + key.Field, Name);

    /// <summary>The enchantment's field keys, each made once (a run reads them on every play; the model is shared by every worker thread).</summary>
    private readonly System.Collections.Concurrent.ConcurrentDictionary<(int Card, string Field), string> _enchantmentKeys = new();

    /// <summary>The orb a run of its own program is: out of its slots (an evoke's), or in them at its index.</summary>
    private static SimOrb? OrbOf(in HookArgs args) =>
        args.Evoked ?? (args.State.Player(args.Orb.Player) is { } player && args.Orb.Index >= 0 && args.Orb.Index < player.Orbs.Count ? player.Orbs[args.Orb.Index] : null);

    /// <summary>The slots of the locals its programs keep (LetStep), by name.</summary>
    private readonly Dictionary<string, int> _localSlots = new(StringComparer.Ordinal);

    /// <summary>Its own commands another class calls (ModelSpec.Commands), compiled, and whether a run asks each test once.</summary>
    private readonly Dictionary<string, (CompiledStep[] Steps, bool AsksOnce)> _commands = new(StringComparer.Ordinal);

    /// <summary>Its own questions read from its code (ModelSpec.Tests), each compiled for its owner.</summary>
    private readonly Dictionary<string, Evaluate> _tests = new(StringComparer.Ordinal);

    /// <summary>Its own whole numbers read from its code (ModelSpec.Numbers), each compiled for its owner.</summary>
    private readonly Dictionary<string, Evaluate> _numbers = new(StringComparer.Ordinal);

    /// <summary>It has this command of its own read (PoisonPower's Trigger).</summary>
    public bool HasCommand(string method) => _commands.ContainsKey(method);

    /// <summary>
    /// One of its own commands, called by another class on its owner's instance of it (Outbreak: PoisonPower.Trigger on each enemy's poison), run
    /// as its code runs it: on the state given, its owner's first copy for a power kept in copies (the instance GetPower gives).
    /// </summary>
    public IEnumerable<SimState> RunCommand(string method, SimState state, int owner)
    {
        if (!_commands.TryGetValue(method, out var command)) return One(state);
        var copies = HasCopies ? CopiesOrOne(state, owner) : AsOne;
        var copy = copies.Count > 0 ? copies[0] : 0;
        if (HasCopies && copy == 0) return One(state);
        return RunSteps(command.Steps, new HookArgs
        {
            State = state, Owner = owner, Play = state.CurrentPlay, Hook = HookName.OwnCommand, Copy = copy, Asked = command.AsksOnce ? new int[_testSlots.Count] : null,
            Locals = _localSlots.Count > 0 ? new decimal[_localSlots.Count] : null,
        });
    }

    /// <summary>One of the code's tests (by its place) is in the condition of more than one step of the program.</summary>
    private static bool GuardsSeveral(ModelSpec program)
    {
        static IEnumerable<string> Tests(HookValue? value) => value switch
        {
            HookTest test => new[] { test.At }.Concat(Tests(test.Test)),
            HookMath math => Tests(math.Left).Concat(Tests(math.Right)),
            HookNot not => Tests(not.Inner),
            HookBound bound => Tests(bound.Value),
            _ => Array.Empty<string>(),
        };
        var places = new HashSet<string>(StringComparer.Ordinal);
        foreach (var step in program.Steps())
            foreach (var place in Tests(step.When).Distinct(StringComparer.Ordinal))
                if (!places.Add(place)) return true;
        return false;
    }

    /// <summary>
    /// Steps compiled in order. A hook that acts logs one firing (the hand-written models' Fire): a draw, energy, a power or an orb, once for the
    /// steps on one condition (<paramref name="firing"/>: the ones before); a counter loop's later rounds log none (<paramref name="firstRound"/>).
    /// </summary>
    private CompiledStep[] CompileSteps(IReadOnlyList<HookStep> steps, List<HookStep> firing, bool firstRound, HookName? hook = null)
    {
        var compiled = new List<CompiledStep>();
        foreach (var step in steps)
        {
            // A power an attack spends (its AfterAttack takes its own stacks: Gigantification's Decrement) acts on that play too (decision #228).
            // A play that changes the state its damage term reads (Slow's SlowAmount++ on every card) acts on that play too (decision #229).
            var acts = step is DrawStep or AutoPlayFromDrawStep or PickToHandStep or GainEnergyStep or GainStarsStep or SummonStep or ApplyPowerStep or ChannelStep or EvokeLastStep or UpgradeCardStep or AfflictCardsStep or ApplyKeywordStep or FreeInHandStep or MakeCopyStep or MakeRandomInHandStep or MakeIntoDrawStep or MakeIntoHandStep or StunStep or MonsterStateStep or KillStep or KillEachStep or EscapeStep
                || hook == HookName.AfterAttack && step is DecrementPowerStep or RemovePowerStep
                // Not a store of 0, which lets go of what it kept (Pen Nib's AttackToDouble = null as its 10th Attack ends: decision #272).
                || hook is HookName.BeforeCardPlayed or HookName.AfterCardPlayed && step is StoreFieldStep { Field: var termField, Value: not HookConstant { Value: 0m } } && _termFields.Contains(termField);
            // An enchantment's effects are its card's (no tab of its own, nothing in the play log: its card's play shows them).
            var onTheSame = acts ? firing.FindIndex(earlier => HookBindings.Alike(earlier.When, step.When)) : -1;
            var fires = firstRound && acts && Spec.Kind != ModelKind.Enchantment && onTheSame < 0;
            if (acts) _matches?.Add($"{hook?.ToString() ?? "(inner)"} {step.GetType().Name} {firing.Count}: {(onTheSame < 0 ? "its own condition" : $"the condition of {onTheSame}")}");
            if (acts) firing.Add(step);
            var runner = Runner(step, fires, firing);
            // A game command with a guard at its start returns there once the fight is ending (decisions #301, #469): a listener the game still tells then (AfterCardPlayed,
            // the death's hooks) flashes, and its command does nothing.
            if (StoppedOnceTheFightEnds.ContainsKey(step.GetType().Name))
            {
                var guarded = runner;
                runner = args => SimEngine.FightOver(args.State) ? One(args.State) : guarded(args);
            }
            // A card made then is logged, and nothing else (decision #473: CardPileCmd.AddGeneratedCardsToCombat logs it before its add returns).
            else if (MadeAsTheFightEnds(step) is { } logged)
            {
                var makes = runner;
                runner = args => SimEngine.FightOver(args.State) ? logged(args) : makes(args);
            }
            var when = step.When == null ? null : Compile(step.When);
            // A projection's kill of an enemy is asked at the least HP it may hold too (decision #851), as its list is (MayBeKept).
            if (when != null && step is KillStep or KillEachStep)
            {
                var asked = when;
                var ofAnEnemy = step is KillEachStep;
                // One whose death the projection follows (decision #909) is asked as the board holds it, as the game asks it.
                when = (in HookArgs args) => (ofAnEnemy || !Who.IsPlayer(args.Owner)) && args.State.Forecasting && (ofAnEnemy || !FollowsOwnersDeath(in args))
                    ? HoldsAtEitherHp(asked, in args) ? 1m : 0m : asked(in args);
            }
            compiled.Add(new CompiledStep(when, runner) { RemovesItself = step is RemovePowerStep { Powers: null } && Spec.Kind == ModelKind.Power });
        }
        return compiled.ToArray();
    }

    /// <summary>
    /// The read steps whose game command returns at its start once the fight is ending (its IsEnding or IsOverOrEnding guard, decision #301), each
    /// with that command: FightEndTests read its guard on both branches. A step whose command has no such guard runs there as its command goes
    /// (decision #469: SimEngine.CommandsFollowedAsTheFightEnds: a heal, max HP, a summon, a damage; a card made, logged only: decision #473).
    /// </summary>
    internal static readonly IReadOnlyDictionary<string, string> StoppedOnceTheFightEnds = new Dictionary<string, string>
    {
        [nameof(GainBlockStep)] = "CreatureCmd.GainBlock",
        [nameof(LoseBlockStep)] = "CreatureCmd.LoseBlock",
        [nameof(DrawStep)] = "CardPileCmd.Draw",
        [nameof(AutoPlayFromDrawStep)] = "CardPileCmd.AutoPlayFromDrawPile",
        [nameof(PickToHandStep)] = "CardSelectCmd.FromCombatPile",
        [nameof(GainEnergyStep)] = "PlayerCmd.GainEnergy",
        [nameof(LoseEnergyStep)] = "PlayerCmd.LoseEnergy",
        [nameof(GainStarsStep)] = "PlayerCmd.GainStars",
        [nameof(ApplyPowerStep)] = "PowerCmd.Apply",
        [nameof(ChannelStep)] = "OrbCmd.Channel",
        [nameof(OrbPassiveStep)] = "OrbCmd.Passive",
        [nameof(UpgradeCardStep)] = "CardCmd.Upgrade",
        [nameof(ReturnToHandStep)] = "CardPileCmd.Add",
        [nameof(AutoPlayItselfStep)] = "CardCmd.AutoPlay",
        [nameof(AutoPlayDrawnStep)] = "CardCmd.AutoPlay",
        [nameof(AfflictDrawnCardStep)] = "CardCmd.Afflict",
        [nameof(AutoPlayFromHandStep)] = "CardCmd.AutoPlay",
        [nameof(AutoPlayLastPlayedStep)] = "CardCmd.AutoPlay",
    };

    /// <summary>
    /// What a step that makes cards does once the fight is ending (decision #473): CardPileCmd.AddGeneratedCardToCombat (AddToCombatAndPreview's
    /// for each card) logs each card it makes, then its add returns and Hook.AfterCardGeneratedForCombat reaches no one, so only the fight's log and
    /// the play's count of cards made have them (SimEngine.MadeAsTheFightEnds). No tab: nothing the play does there shows. Null for a step that makes none.
    /// </summary>
    private Func<HookArgs, IEnumerable<SimState>>? MadeAsTheFightEnds(HookStep step)
    {
        switch (step)
        {
            case MakeCopyStep copy:
                return args =>
                {
                    var card = copy.OfEventCard ? args.State.EventCard : args.Play?.Card;
                    if (!copy.OfEventCard && args.Play == null) return One(args.State);
                    if (card != null && copy.Ethereal && !card.Ethereal) card = card with { Ethereal = true };
                    SimEngine.MadeAsTheFightEnds(args.State, creator: args.Owner, owner: args.Owner, count: 1, card);
                    return One(args.State);
                };
            case MakeRandomInHandStep random:
            {
                var count = Compile(random.Count);
                var card = new SimCard("", random.Type) { RandomClass = true, Ethereal = random.Ethereal };
                var pool = random.Cards;
                return args =>
                {
                    SimEngine.MadeAsTheFightEnds(args.State, creator: args.Owner, owner: args.Owner, count: Math.Max(0, (int)count(in args)), card, OwnersPool(pool, in args));
                    return One(args.State);
                };
            }
            case MakeIntoDrawStep make:
            {
                var into = Compile(make.For);
                var count = make.Count is { } several ? Compile(several) : null;
                var card = new SimCard(make.Card, make.Type) { Tags = make.Tags.ToHashSet() };
                return args =>
                {
                    var player = (int)into(in args);
                    if (Who.IsPlayer(player)) SimEngine.MadeAsTheFightEnds(args.State, creator: make.ByOwner ? args.Owner : Who.None, owner: player, count: count != null ? Math.Max(0, (int)count(in args)) : 1, card);
                    return One(args.State);
                };
            }
            case MakeIntoHandStep intoHand:
            {
                var into = Compile(intoHand.For);
                var count = Compile(intoHand.Count);
                var card = new SimCard(intoHand.Card, intoHand.Type) { Tags = intoHand.Tags.ToHashSet() };
                return args =>
                {
                    var player = (int)into(in args);
                    if (Who.IsPlayer(player))
                        SimEngine.MadeAsTheFightEnds(args.State, creator: intoHand.ByOwner ? args.Owner : Who.None, owner: player, count: Math.Max(0, (int)count(in args)), card);
                    return One(args.State);
                };
            }
            default:
                return null;
        }
    }

    /// <summary>The SimModel method a game hook is answered in (the card events' in AfterCardEvent, a power landing in AfterPowerApplied).</summary>
    public static string SimHookOf(HookName hook) => hook switch
    {
        HookName.BeforeCardPlayed => nameof(BeforeCardPlayed),
        HookName.AfterCardDrawnEarly => nameof(AfterCardDrawnEarly),
        HookName.AfterCardPlayed => nameof(AfterCardPlayed),
        HookName.AfterCardPlayedLate => nameof(AfterCardPlayedLate),
        HookName.AfterPowerAmountChanged => nameof(AfterPowerApplied),
        HookName.BeforeSideTurnEndVeryEarly => nameof(BeforeSideTurnEndVeryEarly),
        HookName.BeforeSideTurnEndEarly => nameof(BeforeSideTurnEndEarly),
        HookName.BeforeSideTurnEnd => nameof(BeforeSideTurnEnd),
        HookName.AfterSideTurnEnd => nameof(AfterSideTurnEnd),
        HookName.AfterSideTurnEndLate => nameof(AfterSideTurnEndLate),
        HookName.ModifyCardPlayCount => nameof(ModifyCardPlayCount),
        HookName.ModifyXValue => nameof(ModifyXValue),
        HookName.AfterModifyingCardPlayCount => nameof(AfterModifyingCardPlayCount),
        HookName.AfterDamageGiven => nameof(AfterDamageGiven),
        HookName.AfterDamageReceived => nameof(AfterDamageReceived),
        HookName.AfterDeath => nameof(AfterDeath),
        HookName.AfterDiedToDoom => nameof(AfterDiedToDoom),
        HookName.ModifyDamageAdditive => nameof(ModifyDamageAdditive),
        HookName.ModifyDamageMultiplicative => nameof(ModifyDamageMultiplicative),
        HookName.ModifyDamageMultiplicativeLate => nameof(ModifyDamageMultiplicativeLate),
        HookName.ModifyBlockAdditive => nameof(ModifyBlockAdditive),
        HookName.ModifyBlockMultiplicative => nameof(ModifyBlockMultiplicative),
        HookName.AfterApplied => nameof(AfterApplied),
        HookName.BeforeApplied => nameof(BeforeApplied),
        HookName.BeforePowerAmountChanged => nameof(BeforePowerAmountChanged),
        HookName.AfterRemoved => nameof(AfterRemoved),
        HookName.BeforeSideTurnStart => nameof(BeforeSideTurnStart),
        HookName.AfterSideTurnStart => nameof(AfterSideTurnStart),
        HookName.AfterSideTurnStartLate => nameof(AfterSideTurnStartLate),
        HookName.AfterEnergyReset => nameof(AfterEnergyReset),
        HookName.AfterEnergyResetLate => nameof(AfterEnergyResetLate),
        HookName.BeforeHandDraw => nameof(BeforeHandDraw),
        HookName.BeforeHandDrawLate => nameof(BeforeHandDrawLate),
        HookName.AfterPlayerTurnStartEarly => nameof(AfterPlayerTurnStartEarly),
        HookName.AfterPlayerTurnStart => nameof(AfterPlayerTurnStart),
        HookName.AfterPlayerTurnStartLate => nameof(AfterPlayerTurnStartLate),
        HookName.AfterOrbChanneled => nameof(AfterOrbChanneled),
        HookName.BeforePotionUsed => nameof(BeforePotionUsed),
        HookName.AfterPotionUsed => nameof(AfterPotionUsed),
        HookName.AfterPotionProcured => nameof(AfterPotionProcured),
        HookName.AfterGoldGained => nameof(AfterGoldGained),
        HookName.AfterHandEmptied => nameof(AfterHandEmptied),
        HookName.AfterCreatureAddedToCombat => nameof(AfterCreatureAddedToCombat),
        HookName.AfterCurrentHpChanged => nameof(AfterCurrentHpChanged),
        HookName.AfterAutoPrePlayPhaseEntered => nameof(AfterAutoPrePlayPhaseEntered),
        HookName.AfterAutoPostPlayPhaseEntered => nameof(AfterAutoPostPlayPhaseEntered),
        HookName.AfterBlockGained => nameof(AfterBlockGained),
        HookName.AfterBlockCleared => nameof(AfterBlockCleared),
        HookName.ModifyHpLostBeforeOsty => nameof(ModifyHpLostBeforeOsty),
        HookName.ModifyHpLostBeforeOstyLate => nameof(ModifyHpLostBeforeOstyLate),
        HookName.ModifyHpLostAfterOsty => nameof(ModifyHpLostAfterOsty),
        HookName.ModifyHpLostAfterOstyLate => nameof(ModifyHpLostAfterOstyLate),
        HookName.AfterModifyingHpLostBeforeOsty or HookName.AfterModifyingHpLostAfterOsty => nameof(AfterModifyingHpLost),
        HookName.AfterModifyingBlockAmount => nameof(AfterModifyingBlockAmount),
        HookName.ModifyOrbValue => nameof(ModifyOrbValue),
        HookName.ModifyOrbPassiveTriggerCounts => nameof(ModifyOrbPassiveTriggerCounts),
        HookName.AfterModifyingOrbPassiveTriggerCount => nameof(AfterModifyingOrbPassiveTriggerCount),
        HookName.AfterOrbEvoked => nameof(AfterOrbEvoked),
        HookName.BeforeAttack => nameof(BeforeAttack),
        HookName.AfterAttack => nameof(AfterAttack),
        HookName.ModifyDamageCap => nameof(ModifyDamageCap),
        HookName.AfterModifyingDamageAmount => nameof(AfterModifyingDamageAmount),
        HookName.BeforeDamageReceived => nameof(BeforeDamageReceived),
        HookName.AfterArrowShot => nameof(AfterArrowShot),
        HookName.AfterArrowImpaled => nameof(AfterArrowImpaled),
        HookName.ModifyPreBlockDamageTarget => nameof(ModifyPreBlockDamageTarget),
        HookName.ModifyUnblockedDamageTarget => nameof(ModifyUnblockedDamageTarget),
        HookName.ShouldAllowHitting => nameof(ShouldAllowHitting),
        HookName.ShouldPlay => nameof(ShouldPlay),
        HookName.ShouldCreatureBeRemovedFromCombatAfterDeath => nameof(ShouldCreatureBeRemovedFromCombatAfterDeath),
        HookName.ShouldStopCombatFromEnding => nameof(ShouldStopCombatFromEnding),
        HookName.AfterBlockBroken => nameof(AfterBlockBroken),
        HookName.ShouldClearBlock => nameof(ShouldClearBlock),
        HookName.ShouldDraw => nameof(ShouldDraw),
        HookName.AfterPreventingDraw => nameof(AfterPreventingDraw),
        HookName.AfterPreventingBlockClear => nameof(AfterPreventingBlockClear),
        HookName.ShouldFlush => nameof(ShouldFlush),
        HookName.ShouldDieLate => nameof(ShouldDieLate),
        HookName.AfterPreventingDeath => nameof(AfterPreventingDeath),
        HookName.ShouldTakeExtraTurnEarly => nameof(ShouldTakeExtraTurnEarly),
        HookName.ShouldTakeExtraTurn => nameof(ShouldTakeExtraTurn),
        HookName.AfterTakingExtraTurn => nameof(AfterTakingExtraTurn),
        HookName.ModifyCardPlayResultLocation => nameof(ModifyCardPlayResultLocation),
        HookName.AfterModifyingCardPlayResultLocation => nameof(AfterModifyingCardPlayResultLocation),
        HookName.ModifyPowerAmountGivenAdditive => nameof(ModifyPowerAmountGivenAdditive),
        HookName.ModifyPowerAmountGivenMultiplicative => nameof(ModifyPowerAmountGivenMultiplicative),
        HookName.AfterModifyingPowerAmountGiven => nameof(AfterModifyingPowerAmountGiven),
        HookName.TryModifyPowerAmountReceived => nameof(TryModifyPowerAmountReceived),
        HookName.AfterModifyingPowerAmountReceived => nameof(AfterModifyingPowerAmountReceived),
        HookName.TryModifyEnergyCostInCombat => nameof(TryModifyEnergyCostInCombat),
        HookName.TryModifyEnergyCostInCombatLate => nameof(TryModifyEnergyCostInCombatLate),
        HookName.TryModifyStarCost => nameof(TryModifyStarCost),
        HookName.TryModifyKeywordsInCombat => nameof(TryModifyKeywordsInCombat),
        // Its power's own question as its owner dies (Creature.RemoveAllPowersAfterDeath): asked of it, never of every listener.
        HookName.ShouldPowerBeRemovedAfterOwnerDeath => nameof(StaysOnDeadOwner),
        HookName.ShouldPowerBeRemovedOnDeath => nameof(ShouldPowerBeRemovedOnDeath),
        // An orb's own programs: the engine runs them where OrbCmd and OrbQueue do (RunOrb), never as a listener's hook; an enchantment's OnPlay
        // where its card plays (RunEnchantment).
        HookName.Passive or HookName.Evoke or HookName.OnPlay => "",
        _ => nameof(AfterCardEvent),
    };

    /// <summary>The game hook a card event is heard in (its After... hook); null for one no game hook hears (energy gained).</summary>
    public static HookName? HookOf(CardEvent cardEvent) => cardEvent switch
    {
        CardEvent.Drawn => HookName.AfterCardDrawn,
        CardEvent.Exhausted => HookName.AfterCardExhausted,
        CardEvent.Discarded => HookName.AfterCardDiscarded,
        CardEvent.Generated => HookName.AfterCardGeneratedForCombat,
        CardEvent.Shuffled => HookName.AfterShuffle,
        CardEvent.StarsSpent => HookName.AfterStarsSpent,
        CardEvent.StarsGained => HookName.AfterStarsGained,
        CardEvent.EnergySpent => HookName.AfterEnergySpent,
        CardEvent.ArrowDislodged => HookName.AfterArrowDislodged,
        _ => null,
    };

    // ---- the hooks

    public override IEnumerable<SimState> BeforeCardPlayed(SimState state, int owner, SimCardPlay play) =>
        Run(HookName.BeforeCardPlayed, new HookArgs { State = state, Owner = owner, Play = play });

    // An enchantment's AfterCardPlayed runs on its own card's plays (SimEngine.RunEnchantment), never as a listener's (decision #725).
    public override IEnumerable<SimState> AfterCardPlayed(SimState state, int owner, SimCardPlay play) =>
        Spec.Kind == ModelKind.Enchantment ? One(state) : Run(HookName.AfterCardPlayed, new HookArgs { State = state, Owner = owner, Play = play });

    public override IEnumerable<SimState> AfterCardPlayedLate(SimState state, int owner, SimCardPlay play) =>
        Run(HookName.AfterCardPlayedLate, new HookArgs { State = state, Owner = owner, Play = play });

    /// <summary>An attack about to make its hits, and one that made them (SimEngine.RunAttack: Hook.BeforeAttack, Hook.AfterAttack), in the play in progress.</summary>
    public override IEnumerable<SimState> BeforeAttack(SimState state, int owner, AttackInfo attack) =>
        Run(HookName.BeforeAttack, new HookArgs { State = state, Owner = owner, Play = state.CurrentPlay, Attack = attack });

    public override IEnumerable<SimState> AfterAttack(SimState state, int owner, AttackInfo attack) =>
        Run(HookName.AfterAttack, new HookArgs { State = state, Owner = owner, Play = state.CurrentPlay, Attack = attack });

    public override IEnumerable<SimState> AfterCardEvent(SimState state, int owner, CardEvent cardEvent, int player) =>
        HookOf(cardEvent) is { } hook ? Run(hook, new HookArgs { State = state, Owner = owner, Play = state.CurrentPlay, Event = cardEvent, Player = player }) : One(state);

    public override IEnumerable<SimState> AfterCardDrawnEarly(SimState state, int owner, int player) =>
        Run(HookName.AfterCardDrawnEarly, new HookArgs { State = state, Owner = owner, Play = state.CurrentPlay, Event = CardEvent.Drawn, Player = player });

    public override IEnumerable<SimState> AfterPowerApplied(SimState state, int owner, PowerId power, int amount, int applier, int target, bool debuff) =>
        Run(HookName.AfterPowerAmountChanged, new HookArgs
        {
            State = state, Owner = owner, Play = state.CurrentPlay, Power = power, PowerAmount = amount, Applier = applier, Target = target, Debuff = debuff,
        });

    public override IEnumerable<SimState> BeforeSideTurnEndVeryEarly(SimState state, int owner) => TurnEnd(HookName.BeforeSideTurnEndVeryEarly, state, owner);
    public override IEnumerable<SimState> BeforeSideTurnEndEarly(SimState state, int owner) => TurnEnd(HookName.BeforeSideTurnEndEarly, state, owner);
    public override IEnumerable<SimState> BeforeSideTurnEnd(SimState state, int owner) => TurnEnd(HookName.BeforeSideTurnEnd, state, owner);
    public override IEnumerable<SimState> AfterSideTurnEnd(SimState state, int owner) => TurnEnd(HookName.AfterSideTurnEnd, state, owner);
    public override IEnumerable<SimState> AfterSideTurnEndLate(SimState state, int owner) => TurnEnd(HookName.AfterSideTurnEndLate, state, owner);
    public override IEnumerable<SimState> BeforeSideTurnStart(SimState state, int owner) => TurnEnd(HookName.BeforeSideTurnStart, state, owner);
    public override IEnumerable<SimState> AfterSideTurnStart(SimState state, int owner) => TurnEnd(HookName.AfterSideTurnStart, state, owner);
    public override IEnumerable<SimState> AfterSideTurnStartLate(SimState state, int owner) => TurnEnd(HookName.AfterSideTurnStartLate, state, owner);
    public override IEnumerable<SimState> AfterEnergyReset(SimState state, int owner, int player) => PlayersTurnStart(HookName.AfterEnergyReset, state, owner, player);
    public override IEnumerable<SimState> AfterEnergyResetLate(SimState state, int owner, int player) => PlayersTurnStart(HookName.AfterEnergyResetLate, state, owner, player);
    public override IEnumerable<SimState> BeforeHandDraw(SimState state, int owner, int player) => PlayersTurnStart(HookName.BeforeHandDraw, state, owner, player);
    public override IEnumerable<SimState> BeforeHandDrawLate(SimState state, int owner, int player) => PlayersTurnStart(HookName.BeforeHandDrawLate, state, owner, player);
    public override IEnumerable<SimState> AfterPlayerTurnStartEarly(SimState state, int owner, int player) => PlayersTurnStart(HookName.AfterPlayerTurnStartEarly, state, owner, player);
    public override IEnumerable<SimState> AfterPlayerTurnStart(SimState state, int owner, int player) => PlayersTurnStart(HookName.AfterPlayerTurnStart, state, owner, player);
    public override IEnumerable<SimState> AfterPlayerTurnStartLate(SimState state, int owner, int player) => PlayersTurnStart(HookName.AfterPlayerTurnStartLate, state, owner, player);
    public override IEnumerable<SimState> AfterAutoPrePlayPhaseEntered(SimState state, int owner, int player) => PlayersTurnStart(HookName.AfterAutoPrePlayPhaseEntered, state, owner, player);

    /// <summary>A player's auto-post-play phase as the players' turn ends (decision #553): its code's steps, the hook's player <paramref name="player"/>.</summary>
    public override IEnumerable<SimState> AfterAutoPostPlayPhaseEntered(SimState state, int owner, int player) =>
        Run(HookName.AfterAutoPostPlayPhaseEntered, new HookArgs { State = state, Owner = owner, Play = state.CurrentPlay, Player = player });

    /// <summary>
    /// A block gain (Hook.AfterBlockGained, decision #559): its code's steps, the creature that gained it <paramref name="gainer"/> (HookWho.Asked), the
    /// block it came to <paramref name="amount"/> (HookFact.BlockModified): Juggernaut's hit on a random enemy, a branch each.
    /// </summary>
    public override IEnumerable<SimState> AfterBlockGained(SimState state, int owner, int gainer, int amount, SimCard? card) =>
        Run(HookName.AfterBlockGained, new HookArgs { State = state, Owner = owner, Play = state.CurrentPlay, Target = gainer, BlockModified = amount }, mayLeaveUntouched: true);

    /// <summary>
    /// A creature's block cleared as its side's turn started (Hook.AfterBlockCleared, decision #567): its code's steps, the creature told
    /// <paramref name="creature"/> (HookWho.Asked): Sparkling Rouge's Strength and Dexterity, Block Next Turn's block. Nothing changes the state before
    /// the run, so one whose every step was skipped leaves it untouched for the hook's loop.
    /// </summary>
    public override IEnumerable<SimState> AfterBlockCleared(SimState state, int owner, int creature) =>
        Run(HookName.AfterBlockCleared, new HookArgs { State = state, Owner = owner, Play = state.CurrentPlay, Target = creature }, mayLeaveUntouched: true);

    /// <summary>A player's next turn's start in a projection (CombatManager.SetupPlayerTurn's hooks): its code's steps, the hook's player <paramref name="player"/>.</summary>
    private IEnumerable<SimState> PlayersTurnStart(HookName hook, SimState state, int owner, int player) =>
        Run(hook, new HookArgs { State = state, Owner = owner, Play = state.CurrentPlay, Player = player });

    /// <summary>Hook.AfterOrbChanneled: an orb was channeled for <paramref name="player"/> (the hook's player, EventIsOwners).</summary>
    public override IEnumerable<SimState> AfterOrbChanneled(SimState state, int owner, int player) =>
        Run(HookName.AfterOrbChanneled, new HookArgs { State = state, Owner = owner, Play = state.CurrentPlay, Player = player });

    /// <summary>Hook.BeforePotionUsed (decision #313): a potion of <see cref="SimPotionUse.Owner"/>'s is about to act (the hook's player its owner, EventIsOwners).</summary>
    public override IEnumerable<SimState> BeforePotionUsed(SimState state, int owner, SimPotionUse use) =>
        Run(HookName.BeforePotionUsed, new HookArgs { State = state, Owner = owner, Play = state.CurrentPlay, Player = use.Owner, Target = use.Target });

    /// <summary>Hook.AfterPotionUsed (decision #313): a potion of <see cref="SimPotionUse.Owner"/>'s acted (Reptile Trinket, Belt Buckle).</summary>
    public override IEnumerable<SimState> AfterPotionUsed(SimState state, int owner, SimPotionUse use) =>
        Run(HookName.AfterPotionUsed, new HookArgs { State = state, Owner = owner, Play = state.CurrentPlay, Player = use.Owner, Target = use.Target });

    /// <summary>Hook.AfterPotionProcured (decision #362): a potion joined <paramref name="player"/>'s belt (the hook's player its owner, EventIsOwners: Belt Buckle).</summary>
    public override IEnumerable<SimState> AfterPotionProcured(SimState state, int owner, int player) =>
        Run(HookName.AfterPotionProcured, new HookArgs { State = state, Owner = owner, Play = state.CurrentPlay, Player = player });

    /// <summary>Hook.AfterGoldGained (decision #362): <paramref name="player"/> gained gold (the hook's player, EventIsOwners: Dragon Fruit).</summary>
    public override IEnumerable<SimState> AfterGoldGained(SimState state, int owner, int player) =>
        Run(HookName.AfterGoldGained, new HookArgs { State = state, Owner = owner, Play = state.CurrentPlay, Player = player });

    /// <summary>Hook.AfterHandEmptied (decision #436): <paramref name="player"/>'s hand holds nothing once their play or use has resolved (the hook's player, EventIsOwners: Unceasing Top).</summary>
    public override IEnumerable<SimState> AfterHandEmptied(SimState state, int owner, int player) =>
        Run(HookName.AfterHandEmptied, new HookArgs { State = state, Owner = owner, Play = state.CurrentPlay, Player = player });

    /// <summary>Hook.AfterCreatureAddedToCombat: the creature added is the one its code is told (HookWho.Asked, HookTarget.Added).</summary>
    public override IEnumerable<SimState> AfterCreatureAddedToCombat(SimState state, int owner, int creature) =>
        Run(HookName.AfterCreatureAddedToCombat, new HookArgs { State = state, Owner = owner, Play = state.CurrentPlay, Target = creature });

    /// <summary>Hook.ModifyOrbValue: the value of its code's first way that holds (Focus: max(value + Amount, 0) on its owner's orbs).</summary>
    public override decimal ModifyOrbValue(SimState state, int owner, OrbCtx orb, decimal value)
    {
        var returns = _returns[(int)HookName.ModifyOrbValue];
        if (returns == null) return value;
        foreach (var copy in HasCopies ? CopiesOrOne(state, owner) : AsOne)
        {
            var args = new HookArgs { State = state, Owner = owner, Hook = HookName.ModifyOrbValue, Orb = orb, OrbValue = value, Copy = copy };
            value = returns(in args);
        }
        return value;
    }

    /// <summary>Hook.ModifyOrbPassiveTriggerCount: the value of its code's first way that holds (Gold-Plated Cables: one more on its owner's front orb).</summary>
    public override int ModifyOrbPassiveTriggerCounts(SimState state, int owner, OrbCtx orb, int count)
    {
        var returns = _returns[(int)HookName.ModifyOrbPassiveTriggerCounts];
        if (returns == null) return count;
        foreach (var copy in HasCopies ? CopiesOrOne(state, owner) : AsOne)
        {
            var args = new HookArgs { State = state, Owner = owner, Hook = HookName.ModifyOrbPassiveTriggerCounts, Orb = orb, TriggerCount = count, Copy = copy };
            count = (int)returns(in args);
        }
        return count;
    }

    /// <summary>Hook.AfterModifyingOrbPassiveTriggerCount: it changed the count (it acted), then its code's steps (a flash), on the state given.</summary>
    public override void AfterModifyingOrbPassiveTriggerCount(SimState state, int owner, OrbCtx orb)
    {
        state.LogFired(Name, amount: 0, owner);
        RunHere(HookName.AfterModifyingOrbPassiveTriggerCount, new HookArgs { State = state, Owner = owner, Play = state.CurrentPlay, Orb = orb });
    }

    /// <summary>Hook.AfterOrbEvoked: an orb was evoked, its targets SimState.OrbTargets (Thunder's damage on the living ones).</summary>
    public override IEnumerable<SimState> AfterOrbEvoked(SimState state, int owner, OrbCtx orb) =>
        Run(HookName.AfterOrbEvoked, new HookArgs { State = state, Owner = owner, Play = state.CurrentPlay, Orb = orb, Player = orb.Player });

    /// <summary>Hook.ModifyCardPlayCount: the value of its code's first way that holds (playCount, playCount + 1...), decided once before the plays.</summary>
    public override int ModifyCardPlayCount(SimState state, int owner, SimCardPlay play, int count)
    {
        var returns = _returns[(int)HookName.ModifyCardPlayCount];
        if (returns == null) return count;
        // Each copy in turn on what the one before it gave (each is a listener of its own in the game).
        foreach (var copy in CopiesOrOne(state, owner))
        {
            var args = new HookArgs { State = state, Owner = owner, Hook = HookName.ModifyCardPlayCount, Play = play, PlayCount = count, Copy = copy };
            count = (int)returns(in args);
        }
        return count;
    }

    /// <summary>Hook.ModifyXValue (decision #489): the value of its code's first way that holds (originalValue, originalValue + Increase...) for the card played.</summary>
    public override int ModifyXValue(SimState state, int owner, SimCardPlay play, int xSoFar)
    {
        var returns = _returns[(int)HookName.ModifyXValue];
        if (returns == null) return xSoFar;
        foreach (var copy in CopiesOrOne(state, owner))
        {
            var args = new HookArgs { State = state, Owner = owner, Hook = HookName.ModifyXValue, Play = play, XSoFar = xSoFar, Copy = copy };
            xSoFar = (int)returns(in args);
        }
        return xSoFar;
    }

    /// <summary>
    /// A new instance of it landed on its owner (PowerModel.AfterApplied, once it's on: SimEngine.ApplyPower): deterministic, on the state
    /// given; for a power kept in copies, the copy that landed (<see cref="Land"/>).
    /// </summary>
    public override void AfterApplied(SimState state, int owner, int applier, int amount) => AfterApplied(state, owner, applier, amount, copy: 0);

    /// <summary>
    /// A new instance of it is about to land on its owner (PowerModel.BeforeApplied, after its amount's passes: SimEngine.ApplyPower runs it once its fresh
    /// state is set, before AfterApplied): deterministic, on the state given.
    /// </summary>
    public override void BeforeApplied(SimState state, int owner, int applier, int amount)
    {
        var steps = _steps[(int)HookName.BeforeApplied];
        if (steps == null) return;
        var args = new HookArgs { State = state, Owner = owner, Hook = HookName.BeforeApplied, Play = state.CurrentPlay, Applier = applier, PowerAmount = amount, Target = owner };
        args = args with { Asked = _asksOnce[(int)HookName.BeforeApplied] ? new int[_testSlots.Count] : null, Taken = _takes[(int)HookName.BeforeApplied] ? new int[1] : null };
        foreach (var branch in RunSteps(steps, args))
            if (!ReferenceEquals(branch, state)) throw new InvalidOperationException($"{Name}: BeforeApplied branched");
    }

    /// <summary>
    /// A power is about to land or change (Hook.BeforePowerAmountChanged, before the amount's passes: SimEngine.ApplyPower): deterministic, on the state given.
    /// </summary>
    public override void BeforePowerAmountChanged(SimState state, int owner, PowerId power, int amount, int target, int applier, int? powerTarget = Who.None)
    {
        var steps = _steps[(int)HookName.BeforePowerAmountChanged];
        if (steps == null) return;
        var args = new HookArgs { State = state, Owner = owner, Hook = HookName.BeforePowerAmountChanged, Play = state.CurrentPlay, Power = power, PowerAmount = amount, Target = target, Applier = applier, PowerTarget = powerTarget };
        args = args with { Asked = _asksOnce[(int)HookName.BeforePowerAmountChanged] ? new int[_testSlots.Count] : null, Taken = _takes[(int)HookName.BeforePowerAmountChanged] ? new int[1] : null };
        foreach (var branch in RunSteps(steps, args))
            if (!ReferenceEquals(branch, state)) throw new InvalidOperationException($"{Name}: BeforePowerAmountChanged branched");
    }

    public void AfterApplied(SimState state, int owner, int applier, int amount, int copy)
    {
        var steps = _steps[(int)HookName.AfterApplied];
        if (steps == null) return;
        var args = new HookArgs { State = state, Owner = owner, Hook = HookName.AfterApplied, Play = state.CurrentPlay, Applier = applier, PowerAmount = amount, Copy = copy };
        args = args with { Asked = _asksOnce[(int)HookName.AfterApplied] ? new int[_testSlots.Count] : null, Taken = _takes[(int)HookName.AfterApplied] ? new int[1] : null };
        foreach (var branch in RunSteps(steps, args))
            if (!ReferenceEquals(branch, state)) throw new InvalidOperationException($"{Name}: AfterApplied branched");
    }

    /// <summary>
    /// It came off its owner (PowerModel.AfterRemoved, told by SimEngine.RemovePower where PowerCmd.Remove runs it): deterministic, on the state
    /// given, its amount the one it had (base.Amount: RemoveInternal leaves it), its applier the one it had (its Data: decision #454).
    /// </summary>
    public override void AfterRemoved(SimState state, int owner, int amount, int data)
    {
        var steps = _steps[(int)HookName.AfterRemoved];
        if (steps == null) return;
        var args = new HookArgs
        {
            State = state, Owner = owner, Hook = HookName.AfterRemoved, Play = state.CurrentPlay, PowerAmount = amount, Applier = DataCreature.In(data),
            Asked = _asksOnce[(int)HookName.AfterRemoved] ? new int[_testSlots.Count] : null, Taken = _takes[(int)HookName.AfterRemoved] ? new int[1] : null,
            Locals = _localSlots.Count > 0 ? new decimal[_localSlots.Count] : null,
        };
        foreach (var branch in RunSteps(steps, args))
            if (!ReferenceEquals(branch, state)) throw new InvalidOperationException($"{Name}: AfterRemoved branched");
    }

    /// <summary>
    /// After it changed a card play's count (a stack used: PowerCmd.Decrement; Throwing Axe's UsedThisCombat; Tag Team's copy off): deterministic, on
    /// the state given. A power kept in copies tells the copies whose own pass changed the count (Hook.AfterModifyingCardPlayCount's modifiers, each
    /// copy one), their passes replayed from <paramref name="countBefore"/> before any is told, as the game decided them all first.
    /// </summary>
    public override void AfterModifyingCardPlayCount(SimState state, int owner, SimCardPlay play, int countBefore)
    {
        var args = new HookArgs { State = state, Owner = owner, Play = play };
        if (!HasCopies)
        {
            RunHere(HookName.AfterModifyingCardPlayCount, args);
            return;
        }
        var returns = _returns[(int)HookName.ModifyCardPlayCount];
        var steps = _steps[(int)HookName.AfterModifyingCardPlayCount];
        if (returns == null || steps == null) return;
        List<int>? changed = null;
        var count = countBefore;
        foreach (var copy in CopiesOrOne(state, owner))
        {
            var passArgs = args with { Hook = HookName.ModifyCardPlayCount, PlayCount = count, Copy = copy };
            var now = (int)returns(in passArgs);
            if (now != count) (changed ??= new()).Add(copy);
            count = now;
        }
        if (changed == null) return;
        foreach (var copy in changed)
        {
            if (!HasCopy(state, owner, copy)) continue;
            var copyArgs = args with
            {
                Hook = HookName.AfterModifyingCardPlayCount, Copy = copy, Asked = _asksOnce[(int)HookName.AfterModifyingCardPlayCount] ? new int[_testSlots.Count] : null,
                Taken = _takes[(int)HookName.AfterModifyingCardPlayCount] ? new int[1] : null, Locals = _localSlots.Count > 0 ? new decimal[_localSlots.Count] : null,
            };
            foreach (var branch in RunSteps(steps, copyArgs))
                if (!ReferenceEquals(branch, state)) throw new InvalidOperationException($"{Name}: AfterModifyingCardPlayCount branched");
        }
    }

    /// <summary>A hit it dealt or took (inside the damage: SimEngine.Damage): deterministic, on the state given, as the hand-written models' are.</summary>
    public override void AfterDamageGiven(SimState state, int owner, DamageEvent hit) => InDamage(HookName.AfterDamageGiven, state, owner, hit);
    public override void AfterDamageReceived(SimState state, int owner, DamageEvent hit) => InDamage(HookName.AfterDamageReceived, state, owner, hit);

    /// <summary>
    /// A creature's block broke (Hook.AfterBlockBroken: inside the damage after its HP loss, SimEngine.Damage, or a block loss, SimEngine.StripBlock):
    /// deterministic, on the state given.
    /// </summary>
    public override void AfterBlockBroken(SimState state, int owner, int target, int? breaker)
    {
        if (_steps[(int)HookName.AfterBlockBroken] == null) return;
        RunHere(HookName.AfterBlockBroken, new HookArgs { State = state, Owner = owner, Play = state.CurrentPlay, Target = target, Breaker = breaker ?? Who.None }, " inside a hit");
    }

    /// <summary>A player tried a shot (Hook.AfterArrowShot, SimEngine.RunShoot): its shooter the hook's player, the shot's arrow SimState.ArrowAwayAt.</summary>
    public override IEnumerable<SimState> AfterArrowShot(SimState state, int owner, int shooter) =>
        Run(HookName.AfterArrowShot, new HookArgs { State = state, Owner = owner, Play = state.CurrentPlay, Player = shooter });

    /// <summary>A player's arrow impaled <paramref name="target"/> (Hook.AfterArrowImpaled, SimEngine.RunImpale): its shooter the hook's player.</summary>
    public override IEnumerable<SimState> AfterArrowImpaled(SimState state, int owner, int target, int shooter) =>
        Run(HookName.AfterArrowImpaled, new HookArgs { State = state, Owner = owner, Play = state.CurrentPlay, Player = shooter, Target = target });

    /// <summary>
    /// A damage worked out, about to meet its target's block (Hook.BeforeDamageReceived: Thorns hits the dealer back), on any creature, inside the
    /// damage: deterministic, on the state given.
    /// </summary>
    public override void BeforeDamageReceived(SimState state, int owner, DamageCtx damage, int amount)
    {
        if (_steps[(int)HookName.BeforeDamageReceived] == null) return;
        RunHere(HookName.BeforeDamageReceived, new HookArgs { State = state, Owner = owner, Play = state.CurrentPlay, Damage = damage, Target = damage.Target }, " inside a hit");
    }

    /// <summary>A hook told inside a hit or a death (on the state given: its run can't branch).</summary>
    private static bool InHit(HookName hook) => hook is HookName.AfterDamageGiven or HookName.AfterDamageReceived or HookName.AfterDeath or HookName.BeforeDamageReceived
        or HookName.AfterCurrentHpChanged;

    /// <summary>
    /// A hook told on the state given, whose run can't branch: a hit's, a card play's count or result location, the amount passes' after-hooks, a power's
    /// own landing and removal (RunHere and the loops beside it), and an attack's in the enemy turn (SimEngine.EnemyAttackHook).
    /// </summary>
    private static bool RunsHere(HookName hook, SimState state) => InHit(hook) || hook is HookName.AfterModifyingCardPlayCount or HookName.AfterBlockBroken
        or HookName.AfterDiedToDoom or HookName.AfterModifyingDamageAmount or HookName.AfterModifyingCardPlayResultLocation or HookName.AfterModifyingPowerAmountGiven
        or HookName.AfterModifyingPowerAmountReceived or HookName.AfterModifyingOrbPassiveTriggerCount or HookName.AfterModifyingBlockAmount
        or HookName.BeforeApplied or HookName.BeforePowerAmountChanged or HookName.AfterApplied or HookName.AfterRemoved
        || hook is HookName.BeforeAttack or HookName.AfterAttack && state.EnemiesSideNow;

    /// <summary>
    /// A creature's HP changed (Hook.AfterCurrentHpChanged, SimEngine.TellHpChanged: inside a hit, a kill, a heal or an HP set, decision #424):
    /// deterministic, on the state given, the creature its HookWho.Asked and the change its HookFact.HpChange.
    /// </summary>
    public override void AfterCurrentHpChanged(SimState state, int owner, int creature, int delta)
    {
        if (_steps[(int)HookName.AfterCurrentHpChanged] == null) return;
        RunHere(HookName.AfterCurrentHpChanged, new HookArgs { State = state, Owner = owner, Play = state.CurrentPlay, Target = creature, HpChange = delta });
    }

    private void InDamage(HookName hook, SimState state, int owner, DamageEvent hit)
    {
        if (_steps[(int)hook] == null) return;
        RunHere(hook, new HookArgs { State = state, Owner = owner, Play = state.CurrentPlay, Hit = hit, Target = hit.Target }, " inside a hit");
    }

    /// <summary>
    /// A hook told on the state given (inside a hit, a death, a power's landing, a pass's after hook): its steps on that state, an error if they
    /// branched. A hook its code doesn't answer runs nothing and makes nothing: these are told to every listener on every hit, so neither the list of
    /// the one state nor an enumerator over it is made for one with no steps (decision #516).
    /// </summary>
    private void RunHere(HookName hook, HookArgs args, string where = "")
    {
        if (_steps[(int)hook] == null) return;
        var branches = Run(hook, args);
        if (branches is IReadOnlyList<SimState> list)
        {
            for (var i = 0; i < list.Count; i++)
                if (!ReferenceEquals(list[i], args.State)) throw new InvalidOperationException($"{Name}: {hook} branched{where}");
            return;
        }
        foreach (var branch in branches)
            if (!ReferenceEquals(branch, args.State)) throw new InvalidOperationException($"{Name}: {hook} branched{where}");
    }

    /// <summary>
    /// A creature died, or a death was held back (AfterDeath, once per death, as the engine tells it: SimEngine.AllyDeaths, PlayerDeaths):
    /// deterministic, on the state given, its wasRemovalPrevented HookFact.RemovalPrevented.
    /// </summary>
    public override void AfterDeath(SimState state, int owner, int dead, bool removalPrevented)
    {
        if (_steps[(int)HookName.AfterDeath] == null) return;
        RunHere(HookName.AfterDeath, new HookArgs { State = state, Owner = owner, Play = state.CurrentPlay, Target = dead, RemovalPrevented = removalPrevented });
    }

    /// <summary>A Doom kill killed these creatures (Hook.AfterDiedToDoom, as DoomPower.DoomKill tells it: SimEngine.TellDiedToDoom): deterministic, on the state given.</summary>
    public override void AfterDiedToDoom(SimState state, int owner, IReadOnlyList<int> creatures)
    {
        if (_steps[(int)HookName.AfterDiedToDoom] == null) return;
        RunHere(HookName.AfterDiedToDoom, new HookArgs { State = state, Owner = owner, Play = state.CurrentPlay, Told = creatures.ToArray() });
    }

    /// <summary>
    /// Its own question (ModelSpec.Tests: DoomPower.IsOwnerDoomed) for a creature that has it, on the state given; null for a question its code
    /// wasn't read for.
    /// </summary>
    public bool? Answers(string question, SimState state, int owner) =>
        _tests.TryGetValue(question, out var test) ? test(new HookArgs { State = state, Owner = owner, Play = state.CurrentPlay }) != 0m : null;

    /// <summary>
    /// Its own whole number (ModelSpec.Numbers: PoisonPower.CalculateTotalDamageNextTurn) for a creature that has it, on the state given, made a whole number as
    /// the method returns it (C#'s (int) of a decimal, toward 0: decision #562); null for a method its code wasn't read for.
    /// </summary>
    public int? Number(string method, SimState state, int owner) =>
        _numbers.TryGetValue(method, out var number) ? (int)number(new HookArgs { State = state, Owner = owner, Play = state.CurrentPlay }) : null;

    /// <summary>
    /// Its tab judged on how the turn ends, by what its AfterDeath waits on (ModelSpec.Outcome): an enemy's own death or an ally's, a warning on a
    /// play that kills it or another enemy; a death on your side's other side, your bonus on a play that kills an enemy in every outcome.
    /// </summary>
    public override OutcomeRule? OutcomeTab(SimState start, SimOutcome now, int owner) => Spec.Outcome switch
    {
        HookOutcome.KillsIt => Who.IsEnemy(owner) ? Models.OutcomeRules.KillsIt(owner) : null,
        HookOutcome.KillsAnother => Who.IsEnemy(owner) ? Models.OutcomeRules.KillsAnother(owner) : null,
        // Yours; or any player's whose death code gives each player on its side (Compost's energy for each living player): yours too.
        HookOutcome.KillsOne => owner == Who.You || Who.IsPlayer(owner) && RewardsItsSide ? Models.OutcomeRules.KillsOne : null,
        HookOutcome.ReactsToHpLoss => ReactsToHpLoss(now, owner),
        // Held to its flash in the play only where every outcome's stun is the play's own (decision #570).
        HookOutcome.Stuns => NextMoveRule(start, now, owner) ?? Models.OutcomeRules.Stuns(now, owner),
        // Its own hit's: stunned when the turn's over, set off after the play (in its turn), so the play check isn't held to it.
        HookOutcome.StunsOnItsOwnHit => Models.OutcomeRules.Stuns(now, owner) is { } stuns ? stuns with { InPlay = false } : null,
        HookOutcome.KillsItself => Who.IsEnemy(owner) && !now.KilledByItsPowerInAll(owner) ? new(Harmful: false, outcome => outcome.KilledByItsPowerInAll(owner)) : null,
        // A block its owner breaks: your play's breaks are yours (every step waits on the breaker), a bonus when every outcome breaks some enemy's.
        HookOutcome.BreaksBlock => owner == Who.You ? new(Harmful: false, outcome => outcome.PlayBreaksBlockInAll) : null,
        HookOutcome.GivesAtLowHp => GivesAtLowHp(start, owner),
        _ => PaysWhereItsDecided ? PaidWhere(now, owner) : null,
    };

    /// <summary>
    /// A power its owner gets at or below a bound of its HP (HookOutcome.GivesAtLowHp, decision #425: Red Skull's Strength at half your max HP), the
    /// bound worked out from its code on the state the play starts from (your max HP as it stands, its own values): on you, from above it, a bonus
    /// on a play that takes your HP to it or below in every outcome (the least HP the play takes, PlayHpLostMin). None at or below it already, nor
    /// where your HP or max HP isn't known, nor a teammate's: the play's HP loss is its own player's.
    /// </summary>
    private OutcomeRule? GivesAtLowHp(SimState start, int owner)
    {
        var bound = LowHpThreshold(start, owner);
        if (bound == null) return null;
        var threshold = bound.Value;
        var hp = start.Player(owner)!.Hp;
        if (hp > threshold) return new OutcomeRule(Harmful: false, outcome => outcome.PlayHpLostMin > 0 && hp - outcome.PlayHpLostMin <= threshold);
        return HealedPast(start, owner, threshold);
    }

    /// <summary>
    /// A play (or a potion's use) that leaves you above the bound from at or below it, as it starts (HookOutcome.GivesAtLowHp, decision #432): its code's
    /// other step takes the power back (Red Skull's Strength, with its Flash()), so a crossed tab, a bonus given up, the play's own. Judged on your HP as
    /// the play leaves it in each of its branches (SimOutcome.PlayEnds), against the bound on your max HP as the play leaves it: set off where some branch
    /// is above it, with their chance, and held to the flash where every one is. Null above it (the bonus tab's side), or where your HP or max HP isn't
    /// known, or for a teammate.
    /// </summary>
    public OutcomeRule? HealedPast(SimState start, int owner)
    {
        var bound = LowHpThreshold(start, owner);
        if (bound == null || start.Player(owner)!.Hp > bound) return null;
        return HealedPast(start, owner, bound.Value);
    }

    private OutcomeRule HealedPast(SimState start, int owner, int threshold)
    {
        var maxHp = start.Player(owner)!.MaxHp;
        // The bound on your max HP as the play leaves it: the same as it starts but where the play changes your max HP (rare: worked out again there).
        bool Above(SimOutcome.PlayEnd end) => end.Hp > (end.MaxHp == maxHp ? threshold : ThresholdAt(start, owner, end.MaxHp));
        return new OutcomeRule(Harmful: true, outcome => outcome.PlayEnds.Any(Above), ChanceOf: outcome => outcome.PlayEndChance(Above),
            HeldEvery: outcome => !outcome.Truncated && outcome.PlayEnds.Count > 0 && outcome.PlayEnds.All(end => end.Known && Above(end)));
    }

    /// <summary>
    /// The HP at or below which its AfterCurrentHpChanged gives its owner its power (HookOutcome.GivesAtLowHp: Red Skull's MaxHp × HpThreshold / 100, its
    /// floor, HP being whole), worked out from its code on <paramref name="start"/> (your max HP as it stands, its own values); null for a model of another
    /// outcome, a teammate, or where your HP or max HP isn't known. What Relic Counters' HP to activation row counts down to too (decision #433).
    /// </summary>
    public int? LowHpThreshold(SimState start, int owner)
    {
        if (Spec.Outcome != HookOutcome.GivesAtLowHp || owner != Who.You
            || start.Player(owner) is not { Died: false, Hp: not int.MaxValue, MaxHp: not int.MaxValue }) return null;
        return ThresholdAt(start, owner, maxHp: null);
    }

    private int ThresholdAt(SimState start, int owner, int? maxHp)
    {
        var bound = _lowHpBound ??= Compile(HookOutcomes.LowHpBound(Spec.Hooks) ?? throw new InvalidOperationException($"{Name}: no HP bound"));
        var state = start;
        if (maxHp is { } changed)
        {
            state = start.Clone();
            state.Player(owner)!.MaxHp = changed;
        }
        // HP is whole: above the bound is above its floor.
        return (int)Math.Floor(bound(new HookArgs { State = state, Owner = owner, Hook = HookName.AfterCurrentHpChanged, Play = state.CurrentPlay }));
    }

    private Evaluate? _lowHpBound;

    /// <summary>Its stun names the move after it (StunStep.NextMove: Asleep's "SLASH_MOVE", Slumber's "ROLL_OUT_MOVE"): read from its code.</summary>
    private bool StunNamesNextMove => (_stunNamesNextMove ??= new(Spec.Steps().OfType<StunStep>().Any(stun => stun.NextMove != null))).Value;

    /// <summary>Its owner's move rules branch on this power (a conditional branch's condition counting it: its HasPower), read from the game's lambdas.</summary>
    private bool BranchesOnIt(SimMoveRules rules)
    {
        static bool Counts(SimCondition? condition, string power) => condition switch
        {
            CountCondition { Counted: SimCounted.MonsterPower, Power: { } counted } => counted.Name == power,
            NotCondition not => Counts(not.Inner, power),
            AllCondition all => all.Parts.Any(part => Counts(part, power)),
            AnyCondition any => any.Parts.Any(part => Counts(part, power)),
            _ => false,
        };
        return rules.Graph.Nodes.Values.OfType<MoveNodeConditional>().Any(node => node.Conditions?.Any(condition => Counts(condition, Name)) == true);
    }

    /// <summary>
    /// Its stun names the move after it, by its id or by the monster's property that holds it (Shriek's TerrorState: decision #930): the adapter reads that
    /// enemy's move rules (SimEnemy.Rules), which its tab compares (NextMoveRule) and the property's move is read from (SimMoveRules.States).
    /// </summary>
    public bool NeedsMoveRules => (_needsMoveRules ??= new(Spec.Steps().OfType<StunStep>().Any(stun => stun.NextMove != null || stun.NextMoveOf != null))).Value;

    private Kept<bool>? _needsMoveRules;

    private Kept<bool>? _stunNamesNextMove;

    /// <summary>
    /// A stun that names the move after it, on an enemy whose move rules branch on this power (decision #307, the owner's rule of 2026-11-25:
    /// Lagavulin Matriarch's SLEEP_BRANCH on HasPower&lt;AsleepPower&gt;, Slumbering Beetle's on Slumber; a sleeping move takes nothing from you
    /// this turn): what the play changes is its next move, rolled as your next turn starts, compared with and without the
    /// play from its move rules on the simulated states (SimEngine.NextMoveAttacks; internal only, the game's intents untouched). Crossed where with
    /// the play it attacks next and ending the turn now it doesn't (asleep and harmless against woken and attacking); none where it attacks next
    /// either way (its last stack: it wakes anyway). Null for any other stun, or with no move rules read (the adapter reads them for every enemy
    /// whose power compares: SimEnemy.Rules): the stun's own rule then.
    /// </summary>
    private OutcomeRule? NextMoveRule(SimState start, SimOutcome now, int owner)
    {
        if (!StunNamesNextMove || !Who.IsEnemy(owner) || start.Enemy(owner) is not { Rules: { } rules } || !BranchesOnIt(rules)) return null;
        if (now.NextAttacksInAll(owner)) return new OutcomeRule(Harmful: true, _ => false);
        return new OutcomeRule(Harmful: true, outcome => outcome.NextAttacksInSome(owner), branch => SimEngine.NextMoveAttacks(branch, owner) == true);
    }

    /// <summary>
    /// Its payout decided where it's paid (decision #239), yours: ending the turn now, does it pay in every outcome? If not, a bonus where the play
    /// makes it pay in every outcome (it sets it up), and a warning where the play lowers the chance it pays, with how much it lowers it (decision
    /// #522: a Strike giving up Art of War where Simpleton's turn's end plays one in half the outcomes); if so, a warning where the play stops it in
    /// some outcome (it gives it up), with the chance of those. Set off after the play (as your turn ends), so the play check can't see it. Not a
    /// teammate's: the play's bonus is its own player's. Each branch's change against ending the turn now is told too (OutcomeRule.Change, decision
    /// #244): on the bonus's side, it pays where ending now doesn't in every outcome (sets it up); on the warning's, it pays nothing (gives it up) or
    /// less than ending now pays in every outcome (makes it smaller: Cloak Clasp's block for a card fewer in hand). The source's settings row shows
    /// the changes it names.
    /// </summary>
    private OutcomeRule? PaidWhere(SimOutcome now, int owner)
    {
        if (owner != Who.You) return null;
        var key = PaidKey(owner);
        // Where its turn doesn't come, nothing to give up or set up: a bonus of the next turn's start (decision #483) where no next turn comes (the fight
        // over, its owner dead); a payout of the turn's end where no turn's end comes to its owner (decision #487: the fight won before it, its owner
        // dead, SimEngine.NoTurnEnds) or where its hook is asked once the turn's end has won the fight (SimKeys.NotAtStake).
        var noTurnEnd = SimKeys.NoTurnEnd(owner);
        var notAtStake = SimKeys.NotAtStake(key);
        bool NoTurn(SimState branch) => PaysNextTurn
            ? SimEngine.FightOver(branch) || branch.Player(owner) is not { Died: false, Hp: > 0 }
            : branch.Payouts.Has(noTurnEnd) || branch.Payouts.Has(notAtStake);
        bool Paid(SimState branch) => branch.Payouts.Has(key) || NoTurn(branch);
        if (!now.InEvery(Paid))
            return new OutcomeRule(Harmful: false, outcome => outcome.InEvery(Paid), InPlay: false,
                Change: branch => Paid(branch) && !NoTurn(branch) ? TabShows.SetsUp : TabShows.None,
                // Ending now loses it in some outcome: a play that loses it in more gives up the difference (decision #522).
                Warning: new OutcomeRule(Harmful: true, _ => false, InPlay: false, Change: branch => Paid(branch) ? TabShows.None : TabShows.GivesUp | TabShows.Reduces,
                    EndingNow: now));
        var least = now.Branches.Count == 0 ? 0 : now.Branches.Min(branch => NoTurn(branch) ? int.MaxValue : branch.Payouts.DataOf(key));
        if (least == int.MaxValue) least = 0;
        return new OutcomeRule(Harmful: true, outcome => !outcome.InEvery(Paid), branch => !Paid(branch), InPlay: false,
            Change: branch => NoTurn(branch) ? TabShows.None : !Paid(branch) ? TabShows.GivesUp | TabShows.Reduces
                : branch.Payouts.DataOf(key) < least ? TabShows.Reduces : TabShows.None);
    }

    /// <summary>
    /// What a payout decided where it's paid pays (decision #244): the amount of its hook's first giving command on its condition (block, damage,
    /// energy, cards drawn, a heal, stars, a power's amount), as its code works it out; 1 for one with no amount (a channel). Kept with the payout in
    /// each branch, so a play that makes it smaller shows.
    /// </summary>
    private static HookValue PaidAmount(ModelSpec spec, HookName hook, HookValue condition, List<string>? matches)
    {
        var steps = spec.Of(hook)?.Steps ?? (IReadOnlyList<HookStep>)Array.Empty<HookStep>();
        for (var at = 0; at < steps.Count; at++)
            if (HookBindings.Alike(steps[at].When, condition) && GivenBy(steps[at]) is { } amount)
            {
                matches?.Add($"payout in {hook}: step {at}'s amount");
                return amount;
            }
        matches?.Add($"payout in {hook}: no step's amount");
        return new HookConstant(1m);
    }

    /// <summary>The amount a giving command gives (block, damage, energy, cards drawn, a heal, max HP, a summon, stars, a power's amount); null for any other.</summary>
    public static HookValue? GivenBy(HookStep step) => step switch
    {
        GainBlockStep gain => gain.Amount,
        DamageStep damage => damage.Amount,
        GainEnergyStep energy => energy.Amount,
        DrawStep draw => draw.Count,
        HealStep heal => heal.Amount,
        GainMaxHpStep maxHp => maxHp.Amount,
        SummonStep summon => summon.Amount,
        GainStarsStep stars => stars.Amount,
        ApplyPowerStep apply => apply.Amount,
        _ => null,
    };

    /// <summary>
    /// Its reaction to its owner losing HP (HookOutcome.ReactsToHpLoss, decision #239), as its acting or flash log says it acted: on you, a bonus when
    /// the play sets it off in every outcome (you lose HP during the play); on an enemy, a warning when the play sets it off in some outcome of the turn
    /// and ending the turn now sets it off in none, with the chance of the outcomes that do. Not a teammate's: the play's HP loss is its own player's.
    /// </summary>
    private OutcomeRule? ReactsToHpLoss(SimOutcome now, int owner)
    {
        // On you, a reaction that spends itself (Slippery's charge: its AfterDamageReceived's Decrement) gives you nothing for the HP: no bonus.
        if (owner == Who.You)
            return Spec.Of(HookName.AfterDamageReceived)?.Steps.Any(step => step is DecrementPowerStep or RemovePowerStep) == true ? null
                : new OutcomeRule(Harmful: false, outcome => outcome.PlayFiredEvery.Has(Name) || outcome.PlayFlashedEvery.Has(Name));
        if (!Who.IsEnemy(owner)) return null;
        bool Acted(SimState branch) => SimOutcome.Acted(branch, Name, owner);
        return now.ActedInAny(Name, owner) ? null : new OutcomeRule(Harmful: true, outcome => outcome.ActedInAny(Name, owner), Acted);
    }

    /// <summary>
    /// Its code plays cards from the top of its owner's draw pile in the turn a play is in (an AutoPlayFromDrawStep: Lost Lute's): the adapter reads how
    /// each plays from there. One at its owner's next turn's start only (Mayhem's auto-pre-play phase) asks none: a projection leaves that hand's draw
    /// out, so what's on top then isn't known (SimEngine.AutoPlayTop).
    /// </summary>
    public bool AutoPlaysFromDrawPile => (_autoPlaysFromDrawPile ??= new((Spec with { Hooks = Spec.Hooks.Where(program => program.Hook != HookName.AfterAutoPrePlayPhaseEntered).ToList() })
        .Steps().Any(step => step is AutoPlayFromDrawStep))).Value;
    private Kept<bool>? _autoPlaysFromDrawPile;

    /// <summary>
    /// The questions to the fight's log whose last play its code replays a copy of (decision #910: AutoPlayLastPlayedStep, History Course's): the adapter reads
    /// which card each finds and how it plays (SimPlayer.LastPlays). Worked out once.
    /// </summary>
    public IReadOnlyList<HistoryQuery> ReplaysLastPlayed => _replaysLastPlayed ??= Spec.Steps().OfType<AutoPlayLastPlayedStep>().Select(step => step.Query).Distinct().ToArray();
    private HistoryQuery[]? _replaysLastPlayed;

    /// <summary>
    /// Its code gives its owner's cards Retain (decision #709): its keyword pass adds Retain on some way (beta's Phantom Blades on its owner's Shivs), or a
    /// hook of its gives it with no step (ModelSpec.GivesRetain: main's). A card joining its owner's hand may keep Retain while it's on, and as it lands each
    /// card in their hand may (SimEngine.RetainGivenAsItJoins, RetainWholeHand). Worked out once.
    /// </summary>
    public bool GivesRetain => (_givesRetain ??= new(Spec.GivesRetain
        || Spec.Of(HookName.TryModifyKeywordsInCombat)?.Returns is { } keywords && HookBound.Through(keywords) is HookWays { Ways: var ways } && ways.Any(way => way.Value is HookConstant { Value: var keyword } && keyword == (int)SimKeyword.Retain))).Value;
    private Kept<bool>? _givesRetain;

    /// <summary>It keeps its applier as its Data (its code asks base.Applier): the engine lands it so (SimEngine.ApplyPower). Worked out once.</summary>
    public bool UsesApplier => (_usesApplier ??= new(Spec.UsesApplier())).Value;
    private Kept<bool>? _usesApplier;

    /// <summary>The classes of the cards its code makes into a draw pile (MakeIntoDrawStep: Biiig Hug's Soot): the adapter reads their profiles for a later draw. Worked out once.</summary>
    public IReadOnlyList<string> CardsMadeIntoDraw => _cardsMadeIntoDraw ??= Spec.Steps().OfType<MakeIntoDrawStep>().Select(make => make.Card).Distinct(StringComparer.Ordinal).ToArray();
    private string[]? _cardsMadeIntoDraw;

    /// <summary>
    /// The classes of the cards its code makes into a hand (MakeIntoHandStep: Withering Presence's Wither): the adapter reads their profiles, what each
    /// does there as the turn ends (SimPlayer.MadeCards). Worked out once.
    /// </summary>
    public override IReadOnlyList<string> CardsMadeIntoHand => _cardsMadeIntoHand ??= Spec.Steps().OfType<MakeIntoHandStep>().Select(make => make.Card).Distinct(StringComparer.Ordinal).ToArray();
    private string[]? _cardsMadeIntoHand;

    /// <summary>
    /// Its own fields its programs read or store (ModelSpec.Fields), and each one's key among its owner's (FieldKey), worked out once: the
    /// adapter seeds them every time it reads the board or a card, and walking the spec each time made garbage on the game's thread.
    /// </summary>
    public IReadOnlyList<(string Field, string Key)> OwnFields => _ownFields ??= Spec.Fields().Select(fieldName => (fieldName, FieldKey(fieldName))).ToArray();
    private (string Field, string Key)[]? _ownFields;

    /// <summary>
    /// A hook of the players' side's turn ending that the turn's end never reaches (decision #490): an earlier part of it won the fight (an orb's passive
    /// in DoTurnEnd killing the last enemy, before Hook.AfterSideTurnEnd: CombatManager's CheckWinCondition ends the combat first). A payout decided
    /// there (Parrying Shield's) is not at stake, as one asked once the fight is won (<see cref="TurnEnd"/>), unless an earlier hook of its already paid it.
    /// </summary>
    public void TurnEndNotReached(string hook, SimState state, int owner)
    {
        if (_paidWhere.Count == 0 || !TurnEndHooks.TryGetValue(hook, out var name) || !_paidWhere.ContainsKey(name)) return;
        var key = PaidKey(owner);
        if (!state.Payouts.Has(key)) state.Payouts = state.Payouts.With(SimKeys.NotAtStake(key), 1);
    }

    /// <summary>The players' side's turn-end hooks a payout can be decided in, by the simulator's name for each (SimModel's: the game's).</summary>
    private static readonly Dictionary<string, HookName> TurnEndHooks = new(StringComparer.Ordinal)
    {
        [nameof(BeforeSideTurnEndVeryEarly)] = HookName.BeforeSideTurnEndVeryEarly, [nameof(BeforeSideTurnEndEarly)] = HookName.BeforeSideTurnEndEarly,
        [nameof(BeforeSideTurnEnd)] = HookName.BeforeSideTurnEnd, [nameof(AfterSideTurnEnd)] = HookName.AfterSideTurnEnd, [nameof(AfterSideTurnEndLate)] = HookName.AfterSideTurnEndLate,
    };

    /// <summary>A hook of the players' side's turn ending (decision #51), in its place among them.</summary>
    private IEnumerable<SimState> TurnEnd(HookName hook, SimState state, int owner)
    {
        var args = new HookArgs { State = state, Owner = owner, Play = state.CurrentPlay };
        // A payout decided where it's paid (Parrying Shield's block as your turn ends): whether its condition holds here, kept in the branch for the
        // tab judged on how the turn ends (decision #239). Its tests are asked as the hook starts, before any of its steps.
        // Asked once an earlier listener's damage won the fight (Hailstorm's before Orichalcum's, in the same Hook.BeforeSideTurnEnd: its listeners are
        // asked to the end), what it gives comes to nothing (CreatureCmd.GainBlock returns at its start once the fight is ending): not at stake (decision #487).
        if (_paidWhere.TryGetValue(hook, out var payouts) && SimEngine.FightOver(state))
            state.Payouts = state.Payouts.With(SimKeys.NotAtStake(PaidKey(owner)), 1);
        else if (payouts != null)
        {
            var asked = args with { Hook = hook };
            foreach (var (condition, amount) in payouts)
                if (condition(in asked) != 0m)
                {
                    // What it pays there too, so a play that makes it smaller shows (decision #244).
                    state.Payouts = state.Payouts.With(PaidKey(owner), 1, data: (int)amount(in asked));
                    break;
                }
        }
        return Run(hook, args);
    }

    public override decimal ModifyDamageAdditive(SimState state, int owner, DamageCtx damage) => Returned(HookName.ModifyDamageAdditive, state, owner, damage, otherwise: 0m);
    public override decimal ModifyDamageMultiplicative(SimState state, int owner, DamageCtx damage) => Returned(HookName.ModifyDamageMultiplicative, state, owner, damage, otherwise: 1m);
    public override decimal ModifyDamageMultiplicativeLate(SimState state, int owner, DamageCtx damage) => Returned(HookName.ModifyDamageMultiplicativeLate, state, owner, damage, otherwise: 1m);
    public override decimal ModifyDamageCap(SimState state, int owner, DamageCtx damage) => Returned(HookName.ModifyDamageCap, state, owner, damage, otherwise: decimal.MaxValue);

    /// <summary>
    /// Its term changed a damage (the game calls Hook.AfterModifyingDamageAmount on such listeners): it acts there, logged as the hand-written
    /// models' FlashesOnDamageModified did, then its code's steps (a flash), inside the damage. A model whose code doesn't answer it does nothing.
    /// </summary>
    public override void AfterModifyingDamageAmount(SimState state, int owner, SimCard? card)
    {
        if (_steps[(int)HookName.AfterModifyingDamageAmount] == null)
        {
            // Its code answers nothing here; its term changing the damage is what it does (ModelSpec.TermActs, decision #247: Conqueror).
            if (Spec.TermActs) state.LogFired(Name, amount: 0, owner);
            return;
        }
        if (Spec.Outcome == null) state.LogFired(Name, amount: 0, owner); // its acting log is its play tab's: one judged on the outcome has none
        RunHere(HookName.AfterModifyingDamageAmount, new HookArgs { State = state, Owner = owner, Play = state.CurrentPlay }, " inside a damage");
    }
    public override decimal ModifyBlockAdditive(SimState state, int owner, BlockCtx block) => Returned(HookName.ModifyBlockAdditive, state, owner, block, otherwise: 0m);

    /// <summary>Hook.ModifyPreBlockDamageTarget: its code's returned creature (Wuppy's Loyalty: its own Wuppy for a powered attack on its player while it lives).</summary>
    public override int ModifyPreBlockDamageTarget(SimState state, int owner, DamageCtx damage, int targetSoFar, decimal amount) =>
        _returns[(int)HookName.ModifyPreBlockDamageTarget] is { } returns
            ? (int)returns(new HookArgs { State = state, Owner = owner, Hook = HookName.ModifyPreBlockDamageTarget, Damage = damage, Play = damage.Play, Target = targetSoFar, HpLost = amount })
            : targetSoFar;

    /// <summary>Hook.ModifyUnblockedDamageTarget: its code's returned creature (Die For You: its own Osty for a powered attack on his player while he lives).</summary>
    public override int ModifyUnblockedDamageTarget(SimState state, int owner, DamageCtx damage, decimal amount) =>
        _returns[(int)HookName.ModifyUnblockedDamageTarget] is { } returns
            ? (int)returns(new HookArgs { State = state, Owner = owner, Hook = HookName.ModifyUnblockedDamageTarget, Damage = damage, Play = damage.Play, Target = damage.Target, HpLost = amount })
            : damage.Target;

    /// <summary>Hook.ShouldAllowHitting of <paramref name="creature"/>: its code's answer (Die For You's and Wuppy's Loyalty's: whether it lives).</summary>
    public override bool ShouldAllowHitting(SimState state, int owner, int creature) =>
        _returns[(int)HookName.ShouldAllowHitting] is not { } returns || returns(new HookArgs { State = state, Owner = owner, Hook = HookName.ShouldAllowHitting, Target = creature }) != 0m;

    /// <summary>Hook.ShouldPlay of an auto-played card (decision #475): its code's answer, the card asked the play's (Smoggy's: not one of its owner's with Smog).</summary>
    public override bool ShouldPlay(SimState state, int owner, SimCardPlay play) =>
        _returns[(int)HookName.ShouldPlay] is not { } returns || returns(new HookArgs { State = state, Owner = owner, Hook = HookName.ShouldPlay, Play = play }) != 0m;

    /// <summary>Hook.ShouldDraw of <paramref name="player"/>'s draw (decision #702): its code's answer (No Draw's and Fiddle's: no for their owner's).</summary>
    public override bool ShouldDraw(SimState state, int owner, int player) =>
        _returns[(int)HookName.ShouldDraw] is not { } returns || returns(new HookArgs { State = state, Owner = owner, Hook = HookName.ShouldDraw, Player = player }) != 0m;

    /// <summary>Hook.ShouldFlush of <paramref name="player"/>'s hand (decision #707): its code's answer (Runic Pyramid's, Well-Laid Plans', Retain Hand's: no for their owner's).</summary>
    public override bool ShouldFlush(SimState state, int owner, int player) =>
        _returns[(int)HookName.ShouldFlush] is not { } returns || returns(new HookArgs { State = state, Owner = owner, Hook = HookName.ShouldFlush, Player = player }) != 0m;

    /// <summary>
    /// It stopped a draw (decision #702): the steps of its ShouldDraw (the Flash() its code makes as it says no: No Draw's), then its AfterPreventingDraw's
    /// (Fiddle's Flash()), deterministic, on the state given.
    /// </summary>
    public override void AfterPreventingDraw(SimState state, int owner, int player)
    {
        RunHere(HookName.ShouldDraw, new HookArgs { State = state, Owner = owner, Play = state.CurrentPlay, Hook = HookName.ShouldDraw, Player = player });
        RunHere(HookName.AfterPreventingDraw, new HookArgs { State = state, Owner = owner, Play = state.CurrentPlay, Hook = HookName.AfterPreventingDraw, Player = player });
    }

    /// <summary>
    /// It kept <paramref name="creature"/>'s block as its side's turn started (decision #706): its AfterPreventingBlockClear's steps (Blur's flash, Sturdy
    /// Clamp's block down to 10), deterministic, on the state given.
    /// </summary>
    public override void AfterPreventingBlockClear(SimState state, int owner, int creature) =>
        RunHere(HookName.AfterPreventingBlockClear, new HookArgs { State = state, Owner = owner, Play = state.CurrentPlay, Hook = HookName.AfterPreventingBlockClear, Target = creature });

    /// <summary>Hook.ShouldDie's late pass of <paramref name="creature"/> at 0 HP (decision #715): its code's answer (Lizard Tail's: no for its owner while unused).</summary>
    public override bool ShouldDieLate(SimState state, int owner, int creature) =>
        _returns[(int)HookName.ShouldDieLate] is not { } returns || returns(new HookArgs { State = state, Owner = owner, Hook = HookName.ShouldDieLate, Target = creature }) != 0m;

    /// <summary>
    /// It held back <paramref name="creature"/>'s death (decision #715): its AfterPreventingDeath's steps (Lizard Tail's flash, its use, its heal from 0),
    /// deterministic, on the state given.
    /// </summary>
    public override void AfterPreventingDeath(SimState state, int owner, int creature) =>
        RunHere(HookName.AfterPreventingDeath, new HookArgs { State = state, Owner = owner, Play = state.CurrentPlay, Hook = HookName.AfterPreventingDeath, Target = creature });

    /// <summary>Hook.ShouldCreatureBeRemovedFromCombatAfterDeath of <paramref name="creature"/>: its code's answer (Die For You keeps its own Osty).</summary>
    public override bool ShouldCreatureBeRemovedFromCombatAfterDeath(SimState state, int owner, int creature) =>
        _returns[(int)HookName.ShouldCreatureBeRemovedFromCombatAfterDeath] is not { } returns
        || returns(new HookArgs { State = state, Owner = owner, Hook = HookName.ShouldCreatureBeRemovedFromCombatAfterDeath, Target = creature }) != 0m;

    /// <summary>Hook.ShouldStopCombatFromEnding: its code's answer (Infested's, Stock's, Steam Eruption's: true).</summary>
    public override bool ShouldStopCombatFromEnding(SimState state, int owner) =>
        _returns[(int)HookName.ShouldStopCombatFromEnding] is { } returns && returns(new HookArgs { State = state, Owner = owner, Hook = HookName.ShouldStopCombatFromEnding }) != 0m;

    /// <summary>
    /// Hook.ModifyCardPlayResultLocation: where its code leaves the played card's location (its first way that holds), decided once before the card
    /// play's plays (SimEngine.DecideCardPlay).
    /// </summary>
    public override SimResultLocation ModifyCardPlayResultLocation(SimState state, int owner, SimCardPlay play, SimResultLocation location) =>
        _returns[(int)HookName.ModifyCardPlayResultLocation] is { } returns
            ? (SimResultLocation)(int)returns(new HookArgs { State = state, Owner = owner, Hook = HookName.ModifyCardPlayResultLocation, Play = play, Location = location })
            : location;

    /// <summary>
    /// Hook.AfterModifyingCardPlayResultLocation, told to the listeners that changed it, before the plays: deterministic, on the state given. Its
    /// return changing where the card goes is what a model whose commands give it no tab does (ModelSpec.TermActs, decision #290: Nostalgia).
    /// </summary>
    public override void AfterModifyingCardPlayResultLocation(SimState state, int owner, SimCardPlay play, SimResultLocation location)
    {
        if (Spec.TermActs) state.LogFired(Name, amount: 0, owner);
        RunHere(HookName.AfterModifyingCardPlayResultLocation, new HookArgs { State = state, Owner = owner, Play = play, Location = location });
    }

    /// <summary>Hook.ModifyPowerAmountGiven's additive pass: its code's term on the amount so far (Snecko Skull's Poison).</summary>
    public override int ModifyPowerAmountGivenAdditive(SimState state, int owner, PowerId power, int amount, int applier, int target, bool debuff) =>
        _returns[(int)HookName.ModifyPowerAmountGivenAdditive] is { } returns
            ? (int)returns(new HookArgs { State = state, Owner = owner, Hook = HookName.ModifyPowerAmountGivenAdditive, Play = state.CurrentPlay, Power = power, PowerAmount = amount, Applier = applier, Target = target, Debuff = debuff, PowerTarget = Who.None })
            : 0;

    /// <summary>Hook.ModifyPowerAmountGiven's multiplicative pass: its code's factor.</summary>
    public override decimal ModifyPowerAmountGivenMultiplicative(SimState state, int owner, PowerId power, int amount, int applier, int target, bool debuff) =>
        _returns[(int)HookName.ModifyPowerAmountGivenMultiplicative] is { } returns
            ? returns(new HookArgs { State = state, Owner = owner, Hook = HookName.ModifyPowerAmountGivenMultiplicative, Play = state.CurrentPlay, Power = power, PowerAmount = amount, Applier = applier, Target = target, Debuff = debuff, PowerTarget = Who.None })
            : 1m;

    /// <summary>
    /// Hook.AfterModifyingPowerAmountGiven, told to the listeners whose term changed the amount: deterministic, on the state given. Its term changing the
    /// amount is what a model whose commands give it no tab does (ModelSpec.TermActs, decision #494: Unsettling Lamp's doubled debuffs).
    /// </summary>
    public override void AfterModifyingPowerAmountGiven(SimState state, int owner, PowerId power)
    {
        if (Spec.TermActs) state.LogFired(Name, amount: 0, owner);
        RunHere(HookName.AfterModifyingPowerAmountGiven, new HookArgs { State = state, Owner = owner, Play = state.CurrentPlay, Power = power });
    }

    /// <summary>
    /// Hook.ModifyPowerAmountReceived's pass: its code's answer (true: its out value is the amount from here on: Ruined Helmet's doubling, Artifact's
    /// 0 for a shown debuff on its owner).
    /// </summary>
    public override bool TryModifyPowerAmountReceived(SimState state, int owner, PowerId power, int amount, int applier, int target, bool debuff, int? powerTarget, out int modified)
    {
        modified = amount;
        var modifies = _modifies[(int)HookName.TryModifyPowerAmountReceived];
        var returns = _returns[(int)HookName.TryModifyPowerAmountReceived];
        if (modifies == null || returns == null) return false;
        var args = new HookArgs
        {
            State = state, Owner = owner, Hook = HookName.TryModifyPowerAmountReceived, Play = state.CurrentPlay, Power = power, PowerAmount = amount, Applier = applier,
            Target = target, Debuff = debuff, PowerTarget = powerTarget,
        };
        if (modifies(in args) == 0m) return false;
        modified = (int)returns(in args);
        return true;
    }

    /// <summary>Hook.ModifyEnergyCostInCombat's first pass: its code's answer (true: its out value is the cost from here on: Curious' Powers 1 less).</summary>
    public override bool TryModifyEnergyCostInCombat(SimState state, int owner, SimCostedCard costed, int cost, out int modified) =>
        TryCost(HookName.TryModifyEnergyCostInCombat, state, owner, costed, cost, out modified);

    /// <summary>Hook.ModifyEnergyCostInCombat's second pass (Free Attack's Attacks in your hand or being played: 0).</summary>
    public override bool TryModifyEnergyCostInCombatLate(SimState state, int owner, SimCostedCard costed, int cost, out int modified) =>
        TryCost(HookName.TryModifyEnergyCostInCombatLate, state, owner, costed, cost, out modified);

    /// <summary>Hook.ModifyStarCost: its code's answer on the star cost so far (Brilliant Scarf's card played as its count says: 0).</summary>
    public override bool TryModifyStarCost(SimState state, int owner, SimCostedCard costed, int cost, out int modified) =>
        TryCost(HookName.TryModifyStarCost, state, owner, costed, cost, out modified);

    /// <summary>Hook.ModifyKeywordsInCombat: the keyword its code adds to the card (Hex's Ethereal on its owner's Hexed cards), None where it adds none.</summary>
    public override SimKeyword TryModifyKeywordsInCombat(SimState state, int owner, SimCostedCard costed) =>
        _returns[(int)HookName.TryModifyKeywordsInCombat] is not { } returns ? SimKeyword.None
            // The card asked about is the hook's player's where it's theirs (card.Owner == base.Owner.Player: HookFact.EventIsOwners).
            : (SimKeyword)(int)returns(new HookArgs { State = state, Owner = owner, Hook = HookName.TryModifyKeywordsInCombat, Play = state.CurrentPlay, Costed = costed, Player = costed.Owner });

    private bool TryCost(HookName hook, SimState state, int owner, SimCostedCard costed, int cost, out int modified)
    {
        modified = cost;
        var modifies = _modifies[(int)hook];
        var returns = _returns[(int)hook];
        if (modifies == null || returns == null) return false;
        // The costed card's owner is the hook's player (card.Owner == base.Owner: HookFact.EventIsOwners).
        var args = new HookArgs { State = state, Owner = owner, Hook = hook, Play = state.CurrentPlay, Costed = costed, CostSoFar = cost, Player = costed.Owner };
        if (modifies(in args) == 0m) return false;
        modified = (int)returns(in args);
        return true;
    }

    /// <summary>Hook.AfterModifyingPowerAmountReceived, told to the listeners whose Try answered true: deterministic, on the state given.</summary>
    public override void AfterModifyingPowerAmountReceived(SimState state, int owner, PowerId power)
    {
        RunHere(HookName.AfterModifyingPowerAmountReceived, new HookArgs { State = state, Owner = owner, Play = state.CurrentPlay, Power = power });
    }

    /// <summary>Hook.ShouldClearBlock of <paramref name="creature"/>: its code's answer (Barricade and Burrowed keep their owner's).</summary>
    public override bool ShouldClearBlock(SimState state, int owner, int creature) =>
        _returns[(int)HookName.ShouldClearBlock] is not { } returns || returns(new HookArgs { State = state, Owner = owner, Hook = HookName.ShouldClearBlock, Target = creature }) != 0m;

    /// <summary>Hook.ShouldTakeExtraTurnEarly of <paramref name="player"/>: its code's answer.</summary>
    public override bool ShouldTakeExtraTurnEarly(SimState state, int owner, int player) =>
        _returns[(int)HookName.ShouldTakeExtraTurnEarly] is { } returns && returns(new HookArgs { State = state, Owner = owner, Hook = HookName.ShouldTakeExtraTurnEarly, Player = player }) != 0m;

    /// <summary>Hook.AfterTakingExtraTurn: the extra turn it gave <paramref name="player"/> begins (the hook's player, EventIsOwners).</summary>
    public override IEnumerable<SimState> AfterTakingExtraTurn(SimState state, int owner, int player) => PlayersTurnStart(HookName.AfterTakingExtraTurn, state, owner, player);

    /// <summary>Hook.ShouldTakeExtraTurn of <paramref name="player"/>: its code's answer (Extra Turn's, Ambergris's: while its amount is above 0, for its owner).</summary>
    public override bool ShouldTakeExtraTurn(SimState state, int owner, int player) =>
        _returns[(int)HookName.ShouldTakeExtraTurn] is { } returns && returns(new HookArgs { State = state, Owner = owner, Hook = HookName.ShouldTakeExtraTurn, Player = player }) != 0m;

    /// <summary>Its ShouldPowerBeRemovedAfterOwnerDeath says no: it stays on its dead owner (Die For You, Wuppy's Loyalty).</summary>
    public override bool StaysOnDeadOwner(SimState state, int owner) =>
        _returns[(int)HookName.ShouldPowerBeRemovedAfterOwnerDeath] is { } returns && returns(new HookArgs { State = state, Owner = owner, Hook = HookName.ShouldPowerBeRemovedAfterOwnerDeath }) == 0m;

    /// <summary>
    /// Hook.ShouldPowerBeRemovedOnDeath of <paramref name="power"/> on <paramref name="dying"/>: its code's answer (Illusion's: no for a buff or a temporary
    /// debuff), the power told by its class (its Type a debuff: SimModels.IsDebuffClass, as power.Type reads).
    /// </summary>
    public override bool ShouldPowerBeRemovedOnDeath(SimState state, int owner, PowerId power, int dying) =>
        _returns[(int)HookName.ShouldPowerBeRemovedOnDeath] is not { } returns
        || returns(new HookArgs { State = state, Owner = owner, Hook = HookName.ShouldPowerBeRemovedOnDeath, Power = power, Debuff = SimModels.IsDebuffClass(power), Target = dying }) != 0m;
    public override decimal ModifyBlockMultiplicative(SimState state, int owner, BlockCtx block) => Returned(HookName.ModifyBlockMultiplicative, state, owner, block, otherwise: 1m);

    /// <summary>
    /// Hook.AfterModifyingBlockAmount: told by the block's gain when its term changed the block (CreatureCmd.GainBlock), with the amount it came to and
    /// the gain's card play (Pael's Legion keeps the play whose block it doubled), inside the gain. Its block term changing a block is what a model whose
    /// commands give it no tab does (ModelSpec.TermActs, decision #269: Pael's Legion).
    /// </summary>
    public override void AfterModifyingBlockAmount(SimState state, int owner, int amount, SimCardPlay? play)
    {
        if (Spec.TermActs) state.LogFired(Name, amount: 0, owner);
        if (_steps[(int)HookName.AfterModifyingBlockAmount] == null) return;
        var args = new HookArgs { State = state, Owner = owner, Play = play, Block = new BlockCtx(Who.None, SimProps.None, play?.Card, play), BlockModified = amount };
        foreach (var branch in Run(HookName.AfterModifyingBlockAmount, args))
            if (!ReferenceEquals(branch, state)) throw new InvalidOperationException($"{Name}: AfterModifyingBlockAmount branched inside a block gain");
    }

    public override decimal ModifyHpLostBeforeOsty(SimState state, int owner, DamageCtx damage, decimal amount) => HpLost(HookName.ModifyHpLostBeforeOsty, state, owner, damage, amount);
    public override decimal ModifyHpLostBeforeOstyLate(SimState state, int owner, DamageCtx damage, decimal amount) => HpLost(HookName.ModifyHpLostBeforeOstyLate, state, owner, damage, amount);
    public override decimal ModifyHpLostAfterOsty(SimState state, int owner, DamageCtx damage, decimal amount) => HpLost(HookName.ModifyHpLostAfterOsty, state, owner, damage, amount);
    public override decimal ModifyHpLostAfterOstyLate(SimState state, int owner, DamageCtx damage, decimal amount) => HpLost(HookName.ModifyHpLostAfterOstyLate, state, owner, damage, amount);

    /// <summary>
    /// An HP-loss pass (Hook.ModifyHpLost*): its code's return on the HP the hit would take, each copy a listener of its own, the amount passed from
    /// one to the next as the game's pipeline passes it.
    /// </summary>
    private decimal HpLost(HookName hook, SimState state, int owner, DamageCtx damage, decimal amount)
    {
        var returns = _returns[(int)hook];
        if (returns == null) return amount;
        if (!HasCopies)
        {
            // One listener (copy 0): no enumerator over the one copy, on every hit.
            var args = new HookArgs { State = state, Owner = owner, Hook = hook, Damage = damage, Play = damage.Play, Target = damage.Target, HpLost = amount };
            return returns(in args);
        }
        foreach (var copy in CopiesOrOne(state, owner))
        {
            var args = new HookArgs { State = state, Owner = owner, Hook = hook, Damage = damage, Play = damage.Play, Target = damage.Target, HpLost = amount, Copy = copy };
            amount = returns(in args);
        }
        return amount;
    }

    /// <summary>
    /// Its pass changed the HP lost (Hook.AfterModifyingHpLostBeforeOsty or AfterOsty, told to each model that did): it acted (its acting log, as every
    /// model that changes an HP loss), then its code's after hook (a flash), on the state given.
    /// </summary>
    public override void AfterModifyingHpLost(SimState state, int owner, bool afterOsty)
    {
        if (Spec.Outcome == null) state.LogFired(Name, amount: 0, owner); // its acting log is its play tab's: one judged on the outcome has none
        var hook = afterOsty ? HookName.AfterModifyingHpLostAfterOsty : HookName.AfterModifyingHpLostBeforeOsty;
        RunHere(hook, new HookArgs { State = state, Owner = owner, Play = state.CurrentPlay }, " inside a hit");
    }

    private decimal Returned(HookName hook, SimState state, int owner, DamageCtx damage, decimal otherwise)
    {
        var returns = _returns[(int)hook];
        if (returns == null) return otherwise;
        if (!HasCopies)
        {
            var args = new HookArgs { State = state, Owner = owner, Damage = damage, Play = damage.Play };
            return returns(in args);
        }
        // Each copy a listener of its own: their terms added (an additive hook) or multiplied (a multiplicative one), as the game's pipeline does.
        var total = otherwise;
        foreach (var copy in CopiesOrOne(state, owner))
        {
            var args = new HookArgs { State = state, Owner = owner, Damage = damage, Play = damage.Play, Copy = copy };
            total = hook == HookName.ModifyDamageAdditive ? total + returns(in args) : hook == HookName.ModifyDamageCap ? Math.Min(total, returns(in args)) : total * returns(in args);
        }
        return total;
    }

    private decimal Returned(HookName hook, SimState state, int owner, BlockCtx block, decimal otherwise)
    {
        var returns = _returns[(int)hook];
        if (returns == null) return otherwise;
        if (!HasCopies)
        {
            var args = new HookArgs { State = state, Owner = owner, Block = block, Play = block.Play };
            var value = returns(in args);
            StoresWorkingOut(hook, args);
            return value;
        }
        var total = otherwise;
        foreach (var copy in CopiesOrOne(state, owner))
        {
            var args = new HookArgs { State = state, Owner = owner, Block = block, Play = block.Play, Copy = copy };
            total = hook == HookName.ModifyBlockAdditive ? total + returns(in args) : total * returns(in args);
        }
        return total;
    }

    /// <summary>
    /// The stores a Modify hook's code makes as it works out its value (Stretch's gaveBonusBlock on the way that gives its bonus: HookReader's
    /// StoresWorkingOut), run once the value is worked out, on the state it was worked out on (they store nothing the value reads). A copied model's
    /// aren't run (none has any): a gap if one did.
    /// </summary>
    private void StoresWorkingOut(HookName hook, in HookArgs args)
    {
        if (_steps[(int)hook] is not { Length: > 0 }) return;
        foreach (var branch in Run(hook, args))
            if (!ReferenceEquals(branch, args.State)) throw new InvalidOperationException($"{Name}: {hook} branched as it worked out its value");
    }

    /// <summary>
    /// A hook's commands in order, each on its own condition asked as it runs (a store before it is seen), each on every branch the ones before
    /// it left: a random target branches, and identical branches merge (SimEngine.Then).
    /// </summary>
    /// <param name="mayLeaveUntouched">The hook's listener loop takes the result as it is (no state changed around it): a run with no step run says so (decision #561).</param>
    private IEnumerable<SimState> Run(HookName hook, HookArgs args, bool mayLeaveUntouched = false)
    {
        var steps = _steps[(int)hook];
        if (steps == null) return One(args.State);
        args = args with
        {
            Hook = hook, Asked = _asksOnce[(int)hook] ? new int[_testSlots.Count] : null, Taken = _takes[(int)hook] ? new int[1] : null,
            Locals = _localSlots.Count > 0 ? new decimal[_localSlots.Count] : null,
        };
        if (_perCopyInHand[(int)hook]) return RunHandCopies(steps, args);
        if (_perCopyPile[(int)hook]) return RunPileCopies(args);
        return HasCopies ? RunCopies(steps, args) : RunSteps(steps, args, mayLeaveUntouched);
    }

    /// <summary>
    /// A card's hook run as each copy in its owner's piles runs it in the game (decisions #549, #550: every card is a listener, told in the game's order of the
    /// cards, PlayerCombatState.AllPiles: hand, draw, discard, exhaust, play, each pile's in its order), every class's whose hook runs so, in one pass: the
    /// engine tells the first such class of an owner the hook and passes over the others (SimEngine.Hook: RunsForEachPileCopy), so copies of different classes
    /// take their turns as their cards lie. Each copy's run is its class's, on every branch the one before left (HookArgs.PileCopy the copy and its place;
    /// SimEngine.PileCopies lists them). A copy a branch no longer holds where it was (an earlier copy's run took it) runs nothing there.
    /// </summary>
    private IEnumerable<SimState> RunPileCopies(HookArgs args)
    {
        var copies = SimEngine.PileCopies(args.State, args.Owner, args.Hook);
        if (copies.Count == 0) return One(args.State);
        IEnumerable<SimState> states = One(args.State);
        var unordered = false;
        foreach (var listed in copies)
        {
            var start = args;
            var model = listed.Copy.Card.Listens == Name ? this : (ReadModel)SimModels.Get(listed.Copy.Card.Listens!)!;
            states = SimEngine.Then(states, branch => SimEngine.HoldsCopy(branch, start.Owner, listed.Copy) ? model.RunForPileCopy(start, branch, listed) : One(branch));
            unordered |= listed.OrderUnknown;
        }
        // What this pass brought back from a pile whose order isn't known is its own (SimKeys.ReturnPass): the hook's next pass in the same play (a second
        // shot's AfterArrowShot) runs its copies after this one's have all acted, so none of this pass's returns makes that one's full hand unknown.
        if (unordered)
        {
            var hook = args.Hook;
            states = SimEngine.Then(states, branch => One(SimEngine.ReturnPassOver(branch, hook)));
        }
        return states;
    }

    /// <summary>One copy's run of a hook run for each copy wherever it is (RunPileCopies), on <paramref name="branch"/>: its class's steps, answers and locals.</summary>
    private IEnumerable<SimState> RunForPileCopy(HookArgs start, SimState branch, SimListedCopy listed)
    {
        var hook = (int)start.Hook;
        return RunSteps(_steps[hook]!, start with
        {
            State = branch, PileCopy = listed, Asked = _asksOnce[hook] ? new int[_testSlots.Count] : null, Taken = _takes[hook] ? new int[1] : null,
            Locals = _localSlots.Count > 0 ? new decimal[_localSlots.Count] : null,
        });
    }

    /// <summary>
    /// Its own <paramref name="hook"/> runs for each copy wherever it is (decision #549: ModelSpec.FollowedByPile): one pass runs every such class's copies of
    /// an owner in the game's order of their cards (RunPileCopies, decision #550).
    /// </summary>
    public bool RunsForEachPileCopy(HookName hook) => _perCopyPile[(int)hook];

    /// <inheritdoc/>
    public override bool RunsForEachPileCopy(string hook) => _perCopyPileHooks.Length > 0 && Array.IndexOf(_perCopyPileHooks, hook) >= 0;

    /// <summary>The names of its hooks that run for each copy wherever it is (SimHookOf), for the engine's listener loop.</summary>
    private readonly string[] _perCopyPileHooks;

    /// <summary>
    /// A card's hook that reads its copy's own facts (decision #503: Regret's BeforeSideTurnEnd), run as each copy of its class runs it in the game (every card is
    /// a listener: CombatState.IterateHookListeners): once for each copy in its owner's hand of the cards acting there as the turn ends, in hand order, each on
    /// every branch the one before left (HookArgs.Copy its place there, from 1). Its reading holds every step to a copy in that hand (CopyInHand): a copy in
    /// another pile does nothing there, and isn't run.
    /// </summary>
    private IEnumerable<SimState> RunHandCopies(CompiledStep[] steps, HookArgs args)
    {
        var cards = args.State.Player(args.Owner)?.TurnEndCards;
        if (cards is not { Count: > 0 }) return One(args.State);
        IEnumerable<SimState> states = One(args.State);
        for (var i = 0; i < cards.Count; i++)
        {
            if (cards[i].Card != Name) continue;
            var start = args;
            var copy = i + 1;
            states = SimEngine.Then(states, branch => RunSteps(steps, start with
            {
                State = branch, Copy = copy, Asked = start.Asked == null ? null : new int[start.Asked.Length], Taken = start.Taken == null ? null : new int[1],
                Locals = start.Locals == null ? null : new decimal[start.Locals.Length],
            }));
        }
        return states;
    }

    /// <summary>
    /// A card's OnTurnEndInHand (decision #503: HookReader.TurnEndInHand, its command read), as CombatManager.DoTurnEndCards runs it for the copy at
    /// <paramref name="index"/> in <paramref name="owner"/>'s hand of the cards acting there (SimPlayer.TurnEndCards), on the state given.
    /// </summary>
    public IEnumerable<SimState> RunInHand(SimState state, int owner, int index)
    {
        if (!_commands.TryGetValue(TurnEndInHandCommand, out var command)) return One(state);
        return RunSteps(command.Steps, new HookArgs
        {
            State = state, Owner = owner, Play = state.CurrentPlay, Hook = HookName.OwnCommand, Copy = index + 1, Asked = command.AsksOnce ? new int[_testSlots.Count] : null,
            Locals = _localSlots.Count > 0 ? new decimal[_localSlots.Count] : null,
        });
    }

    /// <summary>The name of a card's command run as it acts in its owner's hand at their turn's end (HookReader.TurnEndInHand: CardModel.OnTurnEndInHand).</summary>
    public const string TurnEndInHandCommand = "OnTurnEndInHand";

    /// <summary>A card's OnTurnEndInHand is read (decision #503): the engine runs it for each copy of its class acting in hand (SimEngine.CardsActInHand).</summary>
    public bool ActsInHand => Spec.Kind == ModelKind.Card && _commands.ContainsKey(TurnEndInHandCommand);

    /// <summary>
    /// The copy of a card's class a run is for (decision #503): the one at HookArgs.Copy in its owner's hand of the cards acting there (SimPlayer.TurnEndCards),
    /// of its class; null for a run for no copy in that hand.
    /// </summary>
    private TurnEndCard? HandCopy(in HookArgs args) =>
        Spec.Kind == ModelKind.Card && args.Copy > 0 && args.State.Player(args.Owner) is { } player && args.Copy <= player.TurnEndCards.Count
        && player.TurnEndCards[args.Copy - 1] is { } copy && copy.Card == Name ? copy : null;

    /// <summary>Whether a copy a run is for (HookArgs.PileCopy) is in <paramref name="pile"/>: unknown for one whose pile the simulation lost track of (decision #549).</summary>
    private static decimal CopyIn(SimState state, string own, SimFollowedCopy copy, SimCopyPile pile)
    {
        // One in its owner's hand, draw or discard pile, which isn't followed (decision #553: a teammate's): known not to be in the exhaust or play pile.
        if (copy.Pile == SimCopyPile.Unfollowed && pile is SimCopyPile.Exhaust or SimCopyPile.Play) return 0m;
        if (copy.Pile is not (SimCopyPile.Unknown or SimCopyPile.Unfollowed)) return copy.Pile == pile ? 1m : 0m;
        state.Unmodelled ??= $"{own}'s own hook tests its copy's pile, and which pile a copy of it is in isn't followed";
        return 0m;
    }

    /// <summary>
    /// Each copy runs the hook on its own, in the order they landed (each a listener of its own in the game), on every branch the one before it
    /// left; a copy a branch no longer has (it went) runs nothing there. A method of its own so that a model kept as one makes no closure.
    /// </summary>
    private IEnumerable<SimState> RunCopies(CompiledStep[] steps, HookArgs args)
    {
        var copies = CopiesOrOne(args.State, args.Owner);
        IEnumerable<SimState> states = One(args.State);
        foreach (var copy in copies)
        {
            var start = args;
            states = SimEngine.Then(states, branch => HasCopy(branch, start.Owner, copy)
                ? RunSteps(steps, start with
                {
                    State = branch, Copy = copy, Asked = start.Asked == null ? null : new int[start.Asked.Length], Taken = start.Taken == null ? null : new int[1],
                    Locals = start.Locals == null ? null : new decimal[start.Locals.Length],
                })
                : One(branch));
        }
        return states;
    }

    // ---- copies (an instanced power: SimPlayer.Fields / SimEnemy.Fields hold each one as "Name@id", its amount and its applier as Data, and its own
    // state as "Name@id.field"; none listed: the power's entry is the one copy, id 1)

    private readonly string _copyPrefix;

    /// <summary>The ids of its owner's copies, in the order they landed (the power's entry alone: one, id 1); none when the owner has no such power.</summary>
    public IReadOnlyList<int> CopiesOrOne(SimState state, int owner)
    {
        if (!HasCopies) return AsOne;
        var listed = ListedCopies(SimEngine.FieldsOf(state, owner));
        return listed.Count > 0 ? listed : SimEngine.PowersOf(state, owner).Has(ThisPower) ? OneCopy : Array.Empty<int>();
    }

    private static readonly int[] OneCopy = { 1 };

    /// <summary>
    /// One of its values set on its newest copy on <paramref name="owner"/>, or on its one instance (SetAppliedPowerVarAction, decision #434: Monologue's
    /// Strength on the power it just applied), where its code keeps that value as state (a copy's own values: its field). False where it isn't on its
    /// owner, or its code keeps that value as no state (the board's value, the same in every branch: SimState.Vars). <paramref name="adds"/>: the value
    /// is added to the one it has (Crimson Mantle's IncrementSelfDamage, decision #435): its state, or where a new instance starts (its canonical value).
    /// </summary>
    public bool SetNewestVar(SimState state, int owner, string var, int value, bool adds = false)
    {
        var field = HookField.VarPrefix + var;
        if (!SimEngine.PowersOf(state, owner).Has(ThisPower) || !Spec.Fields().Contains(field)) return false;
        var copies = HasCopies ? CopiesOrOne(state, owner) : AsOne;
        var newest = copies.Count == 0 ? 0 : copies.Max();
        var key = newest > 0 ? CopyFieldKey(newest, field) : FieldKey(field);
        if (adds)
        {
            var fields = SimEngine.FieldsOf(state, owner);
            var start = Spec.Values().OfType<HookField>().FirstOrDefault(stored => stored.Field == field)?.Canonical ?? 0m;
            value += (int)(fields.Has(key) ? fields[key] : start);
        }
        SimEngine.SetField(state, owner, key, value);
        return true;
    }

    /// <summary>
    /// The field its code for <paramref name="hook"/> counts down (decision #874: CacophonyPower.AfterCardDrawn's Cards, base.DynamicVars.Cards.BaseValue--
    /// then its damage only where Cards.IntValue &lt;= 0): its first step lowers the field by one, whatever is told, and every other step waits on the field
    /// then being 0 or below. Null where its code there is anything else. Worked out once for each hook.
    /// </summary>
    public HookField? CountdownOf(HookName hook)
    {
        var all = _countdowns ??= Enum.GetValues<HookName>().Select(name => Spec.Of(name) is { } program ? Countdown(program) : null).ToArray();
        return (int)hook < all.Length ? all[(int)hook] : null;
    }
    private HookField?[]? _countdowns;

    private static HookField? Countdown(HookProgram program)
    {
        if (program.Steps.Count < 2) return null;
        var lower = program.Steps[0] as StoreFieldStep;
        var lowered = lower is { When: null } ? HookBound.Through(lower.Value) as HookMath : null;
        var counted = lowered is { Operation: HookOperation.Subtract } ? HookBound.Through(lowered.Left) as HookField : null;
        if (counted == null || counted.Field != lower!.Field || HookBound.Through(lowered!.Right) is not HookConstant { Value: 1m }) return null;
        for (var i = 1; i < program.Steps.Count; i++)
        {
            var when = program.Steps[i].When;
            if (when == null || !AtMostZero(when, counted.Field)) return null;
        }
        return counted;
    }

    /// <summary>A test that holds only where <paramref name="field"/> is 0 or below (!(field &gt; 0), field &lt;= 0, or a conjunction with one).</summary>
    private static bool AtMostZero(HookValue test, string field)
    {
        static bool IsField(HookValue value, string field) => HookBound.Through(value) is HookField { Field: var name } && name == field;
        static bool IsZero(HookValue value) => HookBound.Through(value) is HookConstant { Value: 0m };
        return HookBound.Through(test) switch
        {
            HookTest inner => AtMostZero(inner.Test, field),
            HookMath { Operation: HookOperation.And } both => AtMostZero(both.Left, field) || AtMostZero(both.Right, field),
            HookMath { Operation: HookOperation.LessOrEqual } atMost => IsField(atMost.Left, field) && IsZero(atMost.Right),
            HookNot { Inner: var inner } => HookBound.Through(inner) is HookTest { Test: var negated } ? Above(negated, field) : Above(inner, field),
            _ => false,
        };

        static bool Above(HookValue value, string field) =>
            HookBound.Through(value) is HookMath { Operation: HookOperation.Greater } above && IsField(above.Left, field) && IsZero(above.Right);
    }

    /// <summary>
    /// It hears <paramref name="hook"/> on <paramref name="owner"/> at most <paramref name="times"/> times, where a projection leaves out what tells it (decision
    /// #874: the hand's draw as a turn starts, Cacophony's AfterCardDrawn once a card): where its code there counts down a field (CountdownOf) and every
    /// instance's count is above <paramref name="times"/>, none can reach what it does at 0; each count is lowered by the most it may have heard, kept as the
    /// least it can be (the entry's data: how much higher it may be, as how many it heard isn't known; a read of it is unknown), and true. False, changing
    /// nothing, where one could reach it or its code there isn't a countdown.
    /// </summary>
    public bool CountsDownWithoutActing(SimState state, int owner, HookName hook, int times)
    {
        var counted = CountdownOf(hook);
        if (counted == null || (Spec.Kind == ModelKind.Power && !SimEngine.PowersOf(state, owner).Has(ThisPower))) return false;
        var copies = HasCopies ? CopiesOrOne(state, owner) : AsOne;
        var fields = SimEngine.FieldsOf(state, owner);
        foreach (var copy in copies)
        {
            var key = copy > 0 ? CopyFieldKey(copy, counted.Field) : FieldKey(counted.Field);
            var count = fields.TryGet(key, out var stored, out _) ? stored : (int)counted.Canonical;
            if (count - times <= 0) return false;
        }
        if (HasCopies) ListCopies(state, owner);
        foreach (var copy in copies)
        {
            fields = SimEngine.FieldsOf(state, owner);
            var key = copy > 0 ? CopyFieldKey(copy, counted.Field) : FieldKey(counted.Field);
            var known = fields.TryGet(key, out var stored, out var higherBy);
            SimEngine.SetFields(state, owner, fields.With(key, (known ? stored : (int)counted.Canonical) - times, higherBy + times));
        }
        return true;
    }

    /// <summary>
    /// Its code reads this value of its own somewhere a simulation runs it (a HookVar its programs ask, or its state: the field its stores keep for it).
    /// One it never reads (Ennui's Cards, read only by its BeforeHandDraw, which isn't read and changes nothing a projection follows) changes nothing a
    /// simulation follows when a play sets it. Worked out once.
    /// </summary>
    public bool ReadsVar(string var) => (_varsRead ??= Spec.Values().OfType<HookVar>().Select(read => read.Key)
        .Concat(Spec.Fields().Where(field => field.StartsWith(HookField.VarPrefix, StringComparison.Ordinal)).Select(field => field[HookField.VarPrefix.Length..]))
        .ToHashSet(StringComparer.Ordinal)).Contains(var);
    private HashSet<string>? _varsRead;

    /// <summary>A model kept as one: its single run, copy 0.</summary>
    private static readonly int[] AsOne = { 0 };

    private List<int> ListedCopies(NamedCounts fields)
    {
        var ids = new List<int>();
        foreach (var entry in fields.Items)
            if (entry.Name.StartsWith(_copyPrefix, StringComparison.Ordinal) && entry.Name.IndexOf('.', _copyPrefix.Length) < 0
                && int.TryParse(entry.Name.AsSpan(_copyPrefix.Length), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var id))
                ids.Add(id);
        return ids;
    }

    private string CopyKey(int copy) => _copyPrefix + copy.ToString(System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>
    /// The power's instances on its owner (the game's creature.Powers holds each copy: Rend's count, decision #668): its copies listed, or its entry
    /// as one where none are; 0 where it isn't there. A power kept as one is one instance.
    /// </summary>
    public int Instances(SimState state, int owner)
    {
        if (!SimEngine.PowersOf(state, owner).Has(ThisPower)) return 0;
        if (!HasCopies) return 1;
        var listed = 0;
        foreach (var copy in ListedCopies(SimEngine.FieldsOf(state, owner))) if (CopyOf(state, owner, copy).Amount != 0) listed++;
        return Math.Max(1, listed);
    }

    private bool HasCopy(SimState state, int owner, int copy) =>
        SimEngine.FieldsOf(state, owner).Has(CopyKey(copy)) || copy == 1 && ListedCopies(SimEngine.FieldsOf(state, owner)).Count == 0 && SimEngine.PowersOf(state, owner).Has(ThisPower);

    /// <summary>A copy's amount and applier (its entry; the power's own entry when none is listed).</summary>
    private (int Amount, int Data) CopyOf(SimState state, int owner, int copy)
    {
        var fields = SimEngine.FieldsOf(state, owner);
        var key = CopyKey(copy);
        if (fields.Has(key)) return (fields[key], fields.DataOf(key));
        var powers = SimEngine.PowersOf(state, owner);
        return copy == 1 && powers.Has(ThisPower) ? (powers[ThisPower], powers.DataOf(ThisPower)) : (0, 0);
    }

    /// <summary>The copy of this instanced power the hook running took off its owner (SimState.RemovedByItsHook): the game's instance keeps its values.</summary>
    private RemovedPower? RemovedCopy(in HookArgs args)
    {
        var removed = args.Copy > 0 ? args.State.RemovedByItsHook : null;
        return removed != null && removed.Copy == args.Copy && removed.Owner == args.Owner && removed.Power == ThisPower ? removed : null;
    }

    /// <summary>Its copies listed in its owner's fields (the power's entry as copy 1 when none were), so one can change on its own.</summary>
    private void ListCopies(SimState state, int owner)
    {
        var fields = SimEngine.FieldsOf(state, owner);
        if (ListedCopies(fields).Count > 0) return;
        var powers = SimEngine.PowersOf(state, owner);
        if (powers.Has(ThisPower)) SimEngine.SetFields(state, owner, fields.With(CopyKey(1), powers[ThisPower], powers.DataOf(ThisPower)));
    }

    /// <summary>A copy's amount changed by <paramref name="delta"/>: gone at 0, with its state; the power's entry holds their total, gone with the last.</summary>
    private void ChangeCopy(SimState state, int owner, int copy, int? delta)
    {
        ListCopies(state, owner);
        var fields = SimEngine.FieldsOf(state, owner);
        var key = CopyKey(copy);
        if (!fields.Has(key)) return;
        var amount = fields[key];
        var data = fields.DataOf(key);
        var left = delta is { } change ? amount + change : 0;
        fields = left > 0 ? fields.With(key, left) : WithoutCopy(fields, copy);
        SimEngine.SetFields(state, owner, fields);
        var powers = SimEngine.PowersOf(state, owner);
        var total = powers[ThisPower] - (amount - Math.Max(0, left));
        SimEngine.SetPowers(state, owner, total > 0 && ListedCopies(fields).Count > 0 ? powers.With(ThisPower, total, powers.DataOf(ThisPower)) : powers.Without(ThisPower));
        // The copy gone is a power PowerCmd.Remove took off (each copy is an instance of its own): its AfterRemoved, with the amount it had.
        if (left <= 0) SimEngine.TellRemoved(state, owner, ThisPower, delta == null ? amount : left, data);
    }

    /// <summary>A copy's amount set (PowerModel.SetAmount on it: decision #574); the power's entry holds their total.</summary>
    private void SetCopy(SimState state, int owner, int copy, int amount)
    {
        ListCopies(state, owner);
        var fields = SimEngine.FieldsOf(state, owner);
        var key = CopyKey(copy);
        if (!fields.Has(key)) return;
        var was = fields[key];
        SimEngine.SetFields(state, owner, fields.With(key, amount, fields.DataOf(key)));
        var powers = SimEngine.PowersOf(state, owner);
        SimEngine.SetPowers(state, owner, powers.With(ThisPower, powers[ThisPower] + amount - was, powers.DataOf(ThisPower)));
    }

    private NamedCounts WithoutCopy(NamedCounts fields, int copy)
    {
        var key = CopyKey(copy);
        foreach (var entry in fields.Items)
            if (entry.Name == key || entry.Name.StartsWith(key + ".", StringComparison.Ordinal)) fields = fields.Without(entry.Name);
        return fields;
    }

    /// <summary>
    /// An application landed on its owner (SimEngine.ApplyPower, its amount already in the power's entry): a new copy of its own (Instanced), or
    /// more of its applier's copy (InstancedPerApplier: PowerCmd.FindExistingInstanceForStacking); a new instance's own state starts afresh. The
    /// new copy's id, for its AfterApplied; 0 when it stacked onto one.
    /// </summary>
    public int Land(SimState state, int owner, int applier, int amount, bool had)
    {
        var fields = SimEngine.FieldsOf(state, owner);
        if (!had)
        {
            // A new instance: what an earlier one kept is gone with it (its fields, its copies).
            foreach (var entry in fields.Items)
                if (entry.Name.StartsWith(_copyPrefix, StringComparison.Ordinal) || entry.Name.StartsWith(Name + ".", StringComparison.Ordinal)) fields = fields.Without(entry.Name);
            SimEngine.SetFields(state, owner, Started(fields, copy: 0));
            if (!HasCopies) return 0;
            SimEngine.SetFields(state, owner, Started(fields.With(CopyKey(1), amount, DataCreature.Of(applier)), copy: 1));
            return 1;
        }
        if (!HasCopies) return 0;
        // The copies before this one: listed, or the entry (less what just landed) as copy 1.
        if (ListedCopies(fields).Count == 0)
        {
            var powers = SimEngine.PowersOf(state, owner);
            fields = fields.With(CopyKey(1), powers[ThisPower] - amount, powers.DataOf(ThisPower));
        }
        if (Spec.Copies == PowerCopies.PerApplier)
            foreach (var copy in ListedCopies(fields))
                if (fields.DataOf(CopyKey(copy)) == DataCreature.Of(applier))
                {
                    SimEngine.SetFields(state, owner, fields.With(CopyKey(copy), fields[CopyKey(copy)] + amount));
                    return 0;
                }
        var next = ListedCopies(fields).DefaultIfEmpty(0).Max() + 1;
        SimEngine.SetFields(state, owner, Started(fields.With(CopyKey(next), amount, DataCreature.Of(applier)), next));
        return next;
    }

    /// <summary>A new instance's (or copy's) own data as the game makes it (ModelSpec.Starts: Automation counts down from 10): every other field starts at 0.</summary>
    private NamedCounts Started(NamedCounts fields, int copy)
    {
        if (Spec.Starts is { } starts)
            foreach (var (field, start) in starts) fields = fields.With(copy > 0 ? CopyFieldKey(copy, field) : FieldKey(field), (int)start);
        return fields;
    }

    /// <summary>Compiled steps in order on one branch (see Run).</summary>
    /// <param name="mayLeaveUntouched">Where no step runs and its tests changed nothing, the result says so (SimEngine.Untouched), for a caller that
    /// returns it as it is to a hook's listener loop: AfterBlockGained's (decision #561).</param>
    private static IEnumerable<SimState> RunSteps(CompiledStep[] steps, HookArgs args, bool mayLeaveUntouched = false)
    {
        foreach (var step in steps)
            if (step.RemovesItself) return ClearedRemoval(RunInOrder(steps, args, mayLeaveUntouched: false));
        return RunInOrder(steps, args, mayLeaveUntouched);
    }

    /// <summary>The hook's steps are over: what its own removal kept (SimState.RemovedByItsHook) goes, on every branch they left.</summary>
    private static IEnumerable<SimState> ClearedRemoval(IEnumerable<SimState> states)
    {
        var list = states as IReadOnlyList<SimState> ?? states.ToList();
        foreach (var state in list) state.RemovedByItsHook = null;
        return list;
    }

    private static IEnumerable<SimState> RunInOrder(CompiledStep[] steps, HookArgs args, bool mayLeaveUntouched)
    {
        IReadOnlyList<SimState>? states = null;
        // The branches are merged (a step's result is merged where it ran on several): a step that changes none of them leaves them as they are.
        var merged = false;
        // The last step's own result while the run has one branch, returned as it is where no step after it ran (no array made for the run's).
        IReadOnlyList<SimState>? oneResult = null;
        var ran = false;
        // What its tests can change as they're asked (an unknown's reason, a bound amount taken), so a run whose tests changed one isn't untouched.
        var unmodelled = args.State.Unmodelled;
        var bound = args.State.Bound;
        foreach (var step in steps)
        {
            if (states == null)
            {
                if (step.When != null && step.When(in args) == 0m) continue;
                ran = true;
                var result = step.Run(args);
                var after = result as IReadOnlyList<SimState> ?? result.ToList();
                // One branch: the run's answers and locals stay its own (no copy of them: no other branch shares them). A step's own untouched result
                // isn't the run's (the step may have changed the state around it).
                if (after.Count == 1) { args = args with { State = after[0] }; oneResult = after is SimEngine.Untouched ? null : after; }
                else states = after;
                continue;
            }
            if (StepOnEach(states, step, args, merged) is { } stepped)
            {
                states = stepped;
                merged = true;
            }
        }
        if (states != null) return states;
        if (oneResult != null) return oneResult;
        return !ran && mayLeaveUntouched && ReferenceEquals(args.State.Unmodelled, unmodelled) && ReferenceEquals(args.State.Bound, bound)
            ? new SimEngine.Untouched(args.State)
            : One(args.State);
    }

    /// <summary>
    /// One compiled step on every branch the ones before it left (RunSteps), its condition asked on each, with no closure (decision #561). Null where the
    /// branches were <paramref name="merged"/> and the step ran on none of them, its tests changing nothing: a merge would find nothing to merge.
    /// </summary>
    private static List<SimState>? StepOnEach(IReadOnlyList<SimState> states, CompiledStep step, in HookArgs args, bool merged)
    {
        List<SimState>? next = null;
        var seen = new SimEngine.BranchMerge();
        for (var i = 0; i < states.Count; i++)
        {
            var branch = states[i];
            var branchArgs = args.On(branch);
            var unmodelled = branch.Unmodelled;
            var bound = branch.Bound;
            var skipped = step.When != null && step.When(in branchArgs) == 0m;
            if (next == null)
            {
                if (merged && skipped && ReferenceEquals(branch.Unmodelled, unmodelled) && ReferenceEquals(branch.Bound, bound)) continue;
                // The first branch it changes: the ones before it, as they were, are the merged results so far.
                next = new List<SimState>(states.Count);
                for (var before = 0; before < i; before++) SimEngine.MergeLater(next, ref seen, states[before]);
            }
            if (skipped) SimEngine.MergeLater(next, ref seen, branch);
            else SimEngine.MergeAll(next, ref seen, step.Run(branchArgs));
        }
        return next;
    }

    /// <summary>
    /// The most rounds a counter loop whose bound is read each round runs (RepeatWhileBelowBound): one whose rounds keep raising its bound past this is
    /// unknown from there (LoopPastItsRounds), never cut short as if it ended.
    /// </summary>
    private const int MostBoundRounds = 100;

    internal const string LoopPastItsRounds = "a loop whose rounds kept raising its own bound, past the rounds the simulator follows";

    /// <summary>
    /// A RepeatStep whose bound is read again before each round (decision #756: for (int i = 0; i &lt; base.Amount; i++), the code's compare made each time
    /// round): each branch runs the body while the round's count is below its own bound as it stands then (a Simpleton card Simpleton's pick plays raises it),
    /// and stops where it isn't. Its first round's steps are the first round's (a firing logged once), the rest the later rounds'.
    /// </summary>
    private static IEnumerable<SimState> RepeatWhileBelowBound(in HookArgs args, Evaluate times, CompiledStep[] first, CompiledStep[] later)
    {
        var current = args;
        IEnumerable<SimState> states = One(args.State);
        for (var round = 0; ; round++)
        {
            var index = round;
            var body = round == 0 ? first : later;
            var going = false;
            var next = SimEngine.Then(states, branch =>
            {
                var branchArgs = current.On(branch);
                if (index >= (int)times(in branchArgs)) return One(branch);
                going = true;
                if (index < MostBoundRounds) return RunSteps(body, branchArgs);
                branch.Unmodelled ??= LoopPastItsRounds;
                return One(branch);
            });
            if (!going || round >= MostBoundRounds) return next;
            states = next;
        }
    }

    /// <summary>
    /// A ForEachStep's body for each item its filter lets through (asked of each as the loop reaches it, on each branch), each item starting from the run's
    /// kept answers as the loop started. While the loop has left one branch (a loop of block gains, nearly always) each item runs on it with no closure
    /// (decision #561); once one branches, the rest run on every branch through Then.
    /// </summary>
    private static IEnumerable<SimState> RunEach(List<int> items, in HookArgs args, HookItems over, Evaluate? where, CompiledStep[] body)
    {
        SimState one = args.State;
        IEnumerable<SimState>? oneResult = null;
        for (var i = 0; i < items.Count; i++)
        {
            var current = Into(in args, over, items[i]);
            var branchArgs = current.On(one);
            if (where != null && where(in branchArgs) == 0m) continue;
            var result = RunSteps(body, branchArgs);
            if (result is IReadOnlyList<SimState> { Count: 1 } single)
            {
                one = single[0];
                oneResult = result;
                continue;
            }
            List<SimState> states = SimEngine.Merged(result);
            for (var later = i + 1; later < items.Count; later++) states = EachItemOn(states, Into(in args, over, items[later]), where, body);
            return states;
        }
        return oneResult ?? One(one);
    }

    /// <summary>
    /// One item of RunEach's loop on every branch (merged), once the loop has branched, as Then runs it, with no closure (decision #561): the branches as
    /// they are where its filter let it through on none, its tests changing nothing.
    /// </summary>
    private static List<SimState> EachItemOn(List<SimState> states, in HookArgs current, Evaluate? where, CompiledStep[] body)
    {
        List<SimState>? next = null;
        var seen = new SimEngine.BranchMerge();
        for (var i = 0; i < states.Count; i++)
        {
            var branch = states[i];
            var branchArgs = current.On(branch);
            var unmodelled = branch.Unmodelled;
            var bound = branch.Bound;
            var filtered = where != null && where(in branchArgs) == 0m;
            if (next == null)
            {
                if (filtered && ReferenceEquals(branch.Unmodelled, unmodelled) && ReferenceEquals(branch.Bound, bound)) continue;
                next = new List<SimState>(states.Count);
                for (var before = 0; before < i; before++) SimEngine.MergeLater(next, ref seen, states[before]);
            }
            if (filtered) SimEngine.MergeLater(next, ref seen, branch);
            else SimEngine.MergeAll(next, ref seen, RunSteps(body, branchArgs));
        }
        return next ?? states;
    }

    // ---- commands

    private Func<HookArgs, IEnumerable<SimState>> Runner(HookStep step, bool fires, List<HookStep> firing)
    {
        switch (step)
        {
            case BindStep bind:
            {
                var value = Compile(bind.Value);
                return args =>
                {
                    args.State.Bound = args.State.Bound.With(BoundKey(in args), (int)value(in args));
                    return One(args.State);
                };
            }
            case BindAddStep bindAdd:
            {
                // More on what it bound to the play in progress (inside a hit: no branching), taken back with it.
                var value = Compile(bindAdd.Value);
                return args =>
                {
                    var key = BoundKey(in args);
                    if (args.State.Bound.Has(key)) args.State.Bound = args.State.Bound.With(key, args.State.Bound[key] + (int)value(in args));
                    return One(args.State);
                };
            }
            case UnbindStep:
                return args =>
                {
                    Take(in args);
                    return One(args.State);
                };
            case ChannelStep channel:
            {
                var orb = channel.Orb;
                return args =>
                {
                    if (fires) args.State.LogFired(Name, amount: 0, args.Owner);
                    return SimEngine.ChannelKind(args.State, orb, args.Owner);
                };
            }
            // OrbCmd.EvokeLast: its owner's last orb evoked (a branch per target of a random evoke), nothing with none.
            case EvokeLastStep:
                return args =>
                {
                    if (args.State.Player(args.Owner) is not { Orbs.Count: > 0 }) return One(args.State);
                    if (fires) args.State.LogFired(Name, amount: 0, args.Owner);
                    return SimEngine.EvokeLast(args.State, args.Owner);
                };
            // OrbCmd.Passive of each of its owner's orbs in turn (Emotion Chip's: decision #590), or of its front orb (Loop's: decision #587); nothing with none.
            case OrbPassiveStep { EveryOrb: true } every:
            {
                var counted = every.CountedByHooks;
                return args => SimEngine.EveryOrbPassive(args.State, args.Owner, counted);
            }
            case OrbPassiveStep:
                return args => SimEngine.FrontOrbPassive(args.State, args.Owner);
            case RepeatStep repeat:
            {
                var times = Compile(repeat.Times);
                var first = CompileSteps(repeat.Steps, new List<HookStep>(), firstRound: true);
                var later = CompileSteps(repeat.Steps, new List<HookStep>(), firstRound: false);
                if (repeat.BoundEachRound) return args => RepeatWhileBelowBound(in args, times, first, later);
                return args =>
                {
                    var rounds = (int)times(in args);
                    IEnumerable<SimState> states = One(args.State);
                    for (var round = 0; round < rounds; round++)
                    {
                        var body = round == 0 ? first : later;
                        var current = args;
                        states = SimEngine.Then(states, branch => RunSteps(body, current.On(branch)));
                    }
                    return states;
                };
            }
            case LetStep let:
            {
                // A local kept: worked out here, read later as it was (HookLocal).
                var value = Compile(let.Value);
                var slot = _localSlots[let.Name];
                return args =>
                {
                    if (args.Locals is { } locals) locals[slot] = value(in args);
                    return One(args.State);
                };
            }
            case ForEachStep each:
            {
                // foreach over the items as the loop starts (the players in their order, the hittable enemies, its owner's side): its body once for
                // each the loop's filter lets through (asked of each item as the loop reaches it, on each branch), the item Each. Each item starts
                // from the run's kept answers as the loop started (HookArgs.On copies them): its filter's and body's tests are asked for it, never
                // kept from another item's (SimCoveringFireTests: a dead teammate first, then a living one).
                var body = CompileSteps(each.Steps, new List<HookStep>(), firstRound: true);
                var over = each.Over;
                var where = each.Where == null ? null : Compile(each.Where);
                return args => RunEach(ItemsOf(in args, over), in args, over, where, body);
            }
            case GainBlockStep orbBlock when Spec.Kind == ModelKind.Orb:
            {
                // An orb's block (CreatureCmd.GainBlock of its value, Unpowered: to its owner, or a loop's player), logged as the orb's.
                var amount = Compile(orbBlock.Amount);
                var toEach = orbBlock.To == HookTarget.Each;
                return args => SimEngine.OrbBlock(args.State, args.Orb, evoke: args.Hook == HookName.Evoke, toEach ? args.Each : args.Orb.Player, (int)amount(in args));
            }
            case DamageStep orbDamage when Spec.Kind == ModelKind.Orb:
            {
                // An orb's damage (CreatureCmd.Damage of its value from its owner, Unpowered): a roll's, every enemy's, the weakest's; its targets kept
                // for AfterOrbEvoked.
                var amount = Compile(orbDamage.Amount);
                var props = Compile(orbDamage.Props);
                var target = orbDamage.Target;
                if (target is not (HookTarget.RandomEnemy or HookTarget.AllEnemies or HookTarget.WeakestEnemy or HookTarget.GivenElseRandom)) throw new InvalidOperationException($"{Name}: no orb damage to {target}");
                // The creature its Passive was given (Tesla Coil's target: decision #365), else a roll, as its code's `target ?? NextItem(hittable)`.
                if (target == HookTarget.GivenElseRandom)
                    return args => args.TargetGiven
                        ? SimEngine.OrbDamageAt(args.State, args.Orb, evoke: args.Hook == HookName.Evoke, args.Target, (int)amount(in args), (SimProps)(int)props(in args))
                        : SimEngine.OrbDamage(args.State, args.Orb, evoke: args.Hook == HookName.Evoke, HookTarget.RandomEnemy, (int)amount(in args), (SimProps)(int)props(in args));
                return args => SimEngine.OrbDamage(args.State, args.Orb, evoke: args.Hook == HookName.Evoke, target, (int)amount(in args), (SimProps)(int)props(in args));
            }
            case GainEnergyStep orbEnergy when Spec.Kind == ModelKind.Orb:
            {
                // An orb's energy (PlayerCmd.GainEnergy of its value: Plasma's), for its owner.
                var amount = Compile(orbEnergy.Amount);
                return args => SimEngine.ProcCardEvent(args.State, CardEvent.EnergyGained, (int)amount(in args), args.Orb.Player, indirect: false);
            }
            case StoreFieldStep orbStore when Spec.Kind == ModelKind.Orb:
            {
                // A store to the orb's own field (Glass's _passiveVal, Dark's _evokeVal: its EvokeVal), in its slot; its values then worked out again.
                var value = Compile(orbStore.Value);
                var field = orbStore.Field;
                var aliased = _orbAliases.GetValueOrDefault(field);
                return args =>
                {
                    var stored = (int)value(in args);
                    var index = args.Orb.Index;
                    if (index < 0 || args.State.Player(args.Orb.Player) is not { } owner || index >= owner.Orbs.Count) return One(args.State);
                    var orb = args.State.MutablePlayer(args.Orb.Player).OwnOrbs()[index];
                    if (aliased != null) SetOrbProperty(orb, aliased, stored);
                    else orb.Fields = orb.Fields.With(field, stored);
                    ValuesAgain(args.State, args.Orb.Player, index, orb);
                    return One(args.State);
                };
            }
            // An enchantment's commands are its card's (CardModel.OnPlayWrapper runs them as part of the play): each the simulator's card action for
            // the same game command, as a card's program builds it (SimAdapter.Steps), on its card's owner.
            case GainBlockStep enchantmentBlock when Spec.Kind == ModelKind.Enchantment:
            {
                if (enchantmentBlock.To != null) throw new InvalidOperationException($"{Name}: no enchantment block for {enchantmentBlock.To}");
                var amount = Compile(enchantmentBlock.Amount);
                var props = Compile(enchantmentBlock.Props);
                return args => SimEngine.BlockOnce(args.State, new GainBlockAction(Times: 1, amount(in args), (SimProps)(int)props(in args))
                    { To = args.Owner, Captured = args.Card?.Enchantment?.BlockTerms });
            }
            case DamageStep enchantmentDamage when Spec.Kind == ModelKind.Enchantment:
            {
                // CreatureCmd.Damage of its card's owner from its card, unblockable: the HP its card costs (a card program's LoseHpAction), named by its card
                // (the damage's cardSource is base.Card, its dealer that card's owner: DamageStep.FromThisCard, decision #507).
                var hpProps = (enchantmentDamage.Props as HookConstant)?.Value;
                if (enchantmentDamage.Target != HookTarget.Owner || !enchantmentDamage.FromThisCard || hpProps == null
                    || !((SimProps)(int)hpProps.Value).Has(SimProps.Unblockable))
                    throw new InvalidOperationException($"{Name}: no enchantment damage to {enchantmentDamage.Target}");
                var amount = Compile(enchantmentDamage.Amount);
                return args =>
                {
                    SimEngine.LoseHp(args.State, args.Card?.Name ?? Name, (int)amount(in args), args.Owner, args.Card, (SimProps)(int)hpProps.Value);
                    return One(args.State);
                };
            }
            case DrawStep enchantmentDraw when Spec.Kind == ModelKind.Enchantment:
            {
                // Its card's draws join the hand as they're drawn (decision #189), set off as a card event of the play's (indirect).
                var count = Compile(enchantmentDraw.Count);
                return args => (int)count(in args) is > 0 and var drawn
                    ? SimEngine.CardEventsOf(args.State, new CardEventAction(CardEvent.Drawn, drawn) { Indirect = true, JoinsHand = true, Player = args.Owner })
                    : One(args.State);
            }
            case GainEnergyStep enchantmentEnergy when Spec.Kind == ModelKind.Enchantment:
            {
                var amount = Compile(enchantmentEnergy.Amount);
                return args => (int)amount(in args) is > 0 and var gained
                    ? SimEngine.CardEventsOf(args.State, new CardEventAction(CardEvent.EnergyGained, gained) { Player = args.Owner })
                    : One(args.State);
            }
            case ApplyPowerStep enchantmentPower when Spec.Kind == ModelKind.Enchantment:
            {
                // PowerCmd.Apply from its card (its cardSource): a card's application, on the play's target or every hittable enemy.
                var amount = Compile(enchantmentPower.Amount);
                var power = new PowerId(enchantmentPower.Power);
                var debuff = enchantmentPower.Debuff;
                var to = enchantmentPower.Target switch
                {
                    HookTarget.PlayTarget => ApplyPowerAction.Where.Target,
                    HookTarget.AllEnemies => ApplyPowerAction.Where.AllEnemies,
                    HookTarget.Owner => ApplyPowerAction.Where.You,
                    _ => throw new InvalidOperationException($"{Name}: no enchantment power on {enchantmentPower.Target}"),
                };
                if (enchantmentPower.By != null) throw new InvalidOperationException($"{Name}: no enchantment power applied by another");
                return args => SimEngine.ApplyPowerOf(args.State, new ApplyPowerAction(power, (int)amount(in args)) { To = to, Debuff = debuff });
            }
            case StoreFieldStep enchantmentStore when Spec.Kind == ModelKind.Enchantment:
            {
                // Its own state (its Status), its card's own, in its owner's fields.
                var value = Compile(enchantmentStore.Value);
                var field = enchantmentStore.Field;
                return args =>
                {
                    SimEngine.SetField(args.State, args.Owner, EnchantmentFieldKey(in args, field), (int)value(in args));
                    return One(args.State);
                };
            }
            case FlashStep or GainStarsStep or HealStep or GainMaxHpStep or LoseBlockStep or UnknownStep or SummonStep or ChannelStep or EvokeLastStep or RepeatStep or ForEachStep or LetStep or BindStep or BindAddStep or UnbindStep or RemovePowerStep or DecrementPowerStep or UpgradeCardStep or ApplyKeywordStep or FreeInHandStep or MakeCopyStep or MakeRandomInHandStep or MakeIntoDrawStep or MakeIntoHandStep or StunStep or MonsterStateStep or KillStep or KillEachStep or EscapeStep or SpawnStep or SetHpStep or SetMoveStep
                when Spec.Kind == ModelKind.Enchantment:
                throw new InvalidOperationException($"{Name}: no enchantment command for {step.GetType().Name}");
            case GainBlockStep gain when gain.To == HookTarget.Each:
            {
                // Block for the loop's player (a player's model's: the item each round), through the block pipeline on them, logged under its owner.
                var amount = Compile(gain.Amount);
                var props = Compile(gain.Props);
                return args => SimEngine.ProcBlockFor(args.State, args.Owner, Name, args.Each, amount(in args), (SimProps)(int)props(in args));
            }
            case GainBlockStep gain:
            {
                var amount = Compile(gain.Amount);
                var props = Compile(gain.Props);
                var perCard = PerHandCard(gain.Amount);
                // An enemy's own block (Sneaky's) is its reaction to your play; a player's goes through the proc block, its tab counting it.
                return args => Who.IsEnemy(args.Owner) ? SimEngine.EnemyBlock(args.State, args.Owner, Name, amount(in args), (SimProps)(int)props(in args))
                    : SimEngine.ProcBlock(args.State, args.Owner, Name, amount(in args), (SimProps)(int)props(in args), label: perCard ? PerCardLabel(in args) : null);
            }
            case DamageStep { FromThisCard: true } cardDamage:
            {
                // A card's own damage to its owner from itself (decision #503: Regret's OnTurnEndInHand): CreatureCmd.Damage through the one path for damage
                // to a player (decision #219), its dealer the card's owner (cardSource.Owner.Creature), its card the copy (as the damage math, the HP-loss passes
                // and the hit's reactions see it: Buffer asks whether it's Brightest Flame), named by the copy's title as the game shows it.
                if (cardDamage.Target != HookTarget.Owner) throw new InvalidOperationException($"{Name}: no card's damage to {cardDamage.Target}");
                var amount = Compile(cardDamage.Amount);
                var props = Compile(cardDamage.Props);
                return args =>
                {
                    if (!Who.IsPlayer(args.Owner)) return One(args.State);
                    var copy = HandCopy(in args);
                    SimEngine.DamagePlayer(args.State, copy?.Title ?? Name, args.Owner, amount(in args), (SimProps)(int)props(in args), dealer: args.Owner,
                        card: copy?.Source ?? new SimCard(Name, SimCardType.None));
                    return One(args.State);
                };
            }
            case DamageStep damage:
            {
                var amount = Compile(damage.Amount);
                var props = Compile(damage.Props);
                var noDealer = damage.NoDealer;
                var perCard = PerHandCard(damage.Amount);
                var inScreenOrder = damage.InScreenOrder;
                return damage.Target switch
                {
                    // Hits in the screen's order (decision #574): where a hit's outcome could change a later one's (the enemies' HP followed, two or more hit), unknown.
                    HookTarget.AllEnemies when inScreenOrder => args =>
                    {
                        if (!SimEngine.HitsInScreenOrderMatter(args.State))
                            return SimEngine.ProcDamageAll(args.State, args.Owner, Name, amount(in args), (SimProps)(int)props(in args), noDealer: noDealer, label: perCard ? PerCardLabel(in args) : null);
                        args.State.Unmodelled ??= $"{Name} hits every enemy in the order the screen shows them";
                        return One(args.State);
                    },
                    HookTarget.AllEnemies => args => SimEngine.ProcDamageAll(args.State, args.Owner, Name, amount(in args), (SimProps)(int)props(in args), noDealer: noDealer, label: perCard ? PerCardLabel(in args) : null),
                    HookTarget.RandomEnemy => args => SimEngine.ProcDamageRandom(args.State, args.Owner, Name, amount(in args), (SimProps)(int)props(in args), noDealer: noDealer, label: perCard ? PerCardLabel(in args) : null),
                    HookTarget.PowerOwner => args => SimEngine.ProcDamageOn(args.State, args.Owner, Name, args.Target, amount(in args), (SimProps)(int)props(in args), noDealer: noDealer),
                    // Every living player, in player order (Explosive's: its owner's death hits each), each through the damage on a player (the one
                    // path: SimEngine.DamagePlayer), named in Incoming Damage's breakdown by its owner and its title, as the game shows them.
                    HookTarget.LivingPlayers => args =>
                    {
                        var label = OwnerLabel(in args);
                        var dealt = amount(in args);
                        var dealtProps = (SimProps)(int)props(in args);
                        // One CreatureCmd.Damage of them all: the players it kills are taken once every one's result is in.
                        var outerDeaths = SimEngine.DamageOnEveryPlayerStarts(args.State);
                        foreach (var player in args.State.PlayerIds)
                            if (args.State.Player(player) is { Hp: > 0 })
                                SimEngine.DamagePlayer(args.State, label, player, dealt, dealtProps, noDealer ? null : args.Owner, card: null);
                        SimEngine.DamageOnEveryPlayerEnds(args.State, outerDeaths);
                        return One(args.State);
                    },
                    // The player who played the card (cardPlay.Card.Owner.Creature: Galvanic's), through the damage on a player, while they live.
                    HookTarget.PlayOwner => args => args.Play is { } played && args.State.Player(played.Owner) is { Hp: > 0 }
                        ? SimEngine.ProcDamagePlayer(args.State, args.Owner, Name, played.Owner, amount(in args), (SimProps)(int)props(in args), noDealer: noDealer)
                        : One(args.State),
                    // The damage's dealer (Thorns', Flame Barrier's and Reflect's damage back), while it lives: a player through the damage on a player
                    // (Incoming Damage's breakdown names it by its owner and its title), your Osty through the damage on him, an enemy as any.
                    HookTarget.Dealer => args =>
                    {
                        var dealtBy = args.Damage?.Dealer ?? args.Hit?.Dealer;
                        if (dealtBy == null) return One(args.State);
                        var dealer = dealtBy.Value;
                        if (Who.IsPet(dealer))
                        {
                            if (Who.PetKindOf(dealer) == PetKind.Osty)
                                return SimEngine.ProcDamageOsty(args.State, args.Owner, Name, Who.PetOwnerOf(dealer), amount(in args), (SimProps)(int)props(in args), noDealer: noDealer);
                            args.State.Unmodelled ??= $"{Name}'s damage to a pet that deals none in the simulator";
                            return One(args.State);
                        }
                        if (Who.IsPlayer(dealer))
                            return args.State.Player(dealer) is { Hp: > 0, Died: false }
                                ? SimEngine.ProcDamagePlayer(args.State, args.Owner, Name, dealer, amount(in args), (SimProps)(int)props(in args), noDealer: noDealer, label: OwnerLabel(in args))
                                : One(args.State);
                        return SimEngine.ProcDamageOn(args.State, args.Owner, Name, dealer, amount(in args), (SimProps)(int)props(in args), noDealer: noDealer);
                    },
                    // A loop's enemy (the item each round).
                    HookTarget.Each => args => Who.IsEnemy(args.Each) ? SimEngine.ProcDamageOn(args.State, args.Owner, Name, args.Each, amount(in args), (SimProps)(int)props(in args), noDealer: noDealer) : One(args.State),
                    // The living creatures an evoke acted on (AfterOrbEvoked's targets.Where(c => c.IsAlive): Thunder), each in turn.
                    HookTarget.EvokeTargets => args =>
                    {
                        IEnumerable<SimState> states = One(args.State);
                        foreach (var id in args.State.OrbTargets ?? Array.Empty<int>())
                        {
                            var hit = args;
                            states = SimEngine.Then(states, branch => branch.Enemy(id) is { Alive: true }
                                ? SimEngine.ProcDamageOn(branch, hit.Owner, Name, id, amount(hit.On(branch)), (SimProps)(int)props(hit.On(branch)), noDealer: noDealer) : One(branch));
                        }
                        return states;
                    },
                    // Its owner: a player through the damage on a player (Incoming Damage's breakdown names it as the game does), an enemy as any.
                    HookTarget.Owner => args => Who.IsPlayer(args.Owner)
                        ? SimEngine.ProcDamagePlayer(args.State, args.Owner, Name, args.Owner, amount(in args), (SimProps)(int)props(in args), noDealer: noDealer, label: SimEngine.Title(args.State, args.Owner, Name))
                        : SimEngine.ProcDamageOn(args.State, args.Owner, Name, args.Owner, amount(in args), (SimProps)(int)props(in args), noDealer: noDealer),
                    _ => throw new InvalidOperationException($"{Name}: no damage to {damage.Target}"),
                };
            }
            case SummonStep summon:
            {
                // OstyCmd.Summon as the engine runs it (SimEngine.Summon), for the player its code names; a summon tab counts what it summons.
                var amount = Compile(summon.Amount);
                var tallies = Tab == TabKind.Summon;
                return args =>
                {
                    var summoner = summon.Summoner switch
                    {
                        HookTarget.Owner => args.Owner,
                        HookTarget.PlayOwner => args.Play?.Owner ?? Who.None,
                        // The hit's dealer's player: a pet's (Osty's); no one else's dealer has one.
                        HookTarget.Dealer when summon.PetOwner => Who.PetOwnerOf(args.Damage?.Dealer ?? args.Hit?.Dealer ?? Who.None),
                        _ => Who.None,
                    };
                    if (!Who.IsPlayer(summoner) || args.State.Player(summoner) == null) return One(args.State);
                    if (fires && !tallies) args.State.LogFired(Name, amount: 0, args.Owner);
                    var states = SimEngine.Summon(args.State, summoner, amount(in args), tallies ? Name : null, args.Owner, firing: fires);
                    // Inside a hit no hook can branch: the summon's own hooks (Hook.AfterSummon, AfterOstyRevived) must leave the one state.
                    if (!InHit(args.Hook)) return states;
                    var list = states.ToList();
                    if (list.Count != 1 || !ReferenceEquals(list[0], args.State)) args.State.Unmodelled ??= $"{Name}'s summon inside a hit set off hooks that branch";
                    return One(args.State);
                };
            }
            case HealStep heal:
            {
                var amount = Compile(heal.Amount);
                var ofTarget = heal.OfTarget;
                return args =>
                {
                    SimEngine.Heal(args.State, ofTarget ? args.Target : args.Owner, (int)amount(in args));
                    return One(args.State);
                };
            }
            case GainMaxHpStep maxHp:
            {
                var amount = Compile(maxHp.Amount);
                return args =>
                {
                    SimEngine.GainMaxHp(args.State, args.Owner, (int)amount(in args));
                    return One(args.State);
                };
            }
            // Only a projection runs it, and nothing it does there is what a projection follows (decision #308): it goes on past it, and a listener on the
            // board may hear what its commands set off (decision #867).
            case UnknownStep { ForecastIgnores: true } skipped:
            {
                var tells = skipped.Tells;
                var source = skipped.Why;
                var powerTold = skipped.PowerTold;
                var notIntoTheDeck = skipped.NotIntoTheDeck;
                var about = skipped.About;
                return args =>
                {
                    SimEngine.SkipHeard(args.State, tells, args.Owner, source, powerTold, notIntoTheDeck: notIntoTheDeck, about: about);
                    return One(args.State);
                };
            }
            // What it changes is only what a later read of a cost reads (decision #515): a cost read after it is unknown, with why.
            case UnknownStep { Scope: UnknownScope.Costs } costs:
            {
                var why = costs.Why;
                return args =>
                {
                    args.State.CostsUnknown ??= why;
                    return One(args.State);
                };
            }
            // What it changes is only its own card's values, which only a later play of that card reads: an auto-play from the hand after it is unknown.
            case UnknownStep { Scope: UnknownScope.AutoPlays }:
                return args =>
                {
                    args.State.AutoPlaysUnknown = true;
                    return One(args.State);
                };
            case UnknownStep unknown:
            {
                var why = unknown.Why;
                return args =>
                {
                    args.State.Unmodelled ??= why;
                    return One(args.State);
                };
            }
            case LoseBlockStep loss:
            {
                var amount = Compile(loss.Amount);
                var byOwner = loss.ByOwner;
                var ofTarget = loss.OfTarget;
                return args =>
                {
                    SimEngine.LoseBlock(args.State, ofTarget ? args.Target : args.Owner, (int)Math.Min(int.MaxValue, amount(in args)), byOwner ? args.Owner : null);
                    return One(args.State);
                };
            }
            case DrawStep draw:
            {
                var count = Compile(draw.Count);
                return args => Cause(args, CardEvent.Drawn, (int)count(in args), fires);
            }
            case AutoPlayFromDrawStep autoPlay:
            {
                // CardPileCmd.AutoPlayFromDrawPile from the top of its owner's draw pile: none to play does nothing; each card as the engine plays it.
                var count = Compile(autoPlay.Count);
                var forceExhaust = autoPlay.ForceExhaust;
                return args =>
                {
                    var cards = (int)count(in args);
                    if (cards <= 0 || !Who.IsPlayer(args.Owner)) return One(args.State);
                    if (fires) args.State.LogFired(Name, amount: 0, args.Owner);
                    return SimEngine.AutoPlayFromDraw(args.State, args.Owner, cards, forceExhaust);
                };
            }
            case PickToHandStep pick:
            {
                // Its owner's pick of its count of cards from their draw pile into their hand (decision #488): their later decision, a branch per way.
                var count = Compile(pick.Count);
                return args =>
                {
                    var cards = (int)count(in args);
                    if (cards <= 0 || !Who.IsPlayer(args.Owner)) return One(args.State);
                    if (fires) args.State.LogFired(Name, amount: 0, args.Owner);
                    return SimEngine.PickFromDrawToHand(args.State, args.Owner, cards);
                };
            }
            case GainEnergyStep energy:
            {
                var amount = Compile(energy.Amount);
                var toEach = energy.To == HookTarget.Each;
                return args => Cause(args, CardEvent.EnergyGained, (int)amount(in args), fires, toEach ? args.Each : args.Owner);
            }
            case LoseEnergyStep loss:
            {
                // PlayerCmd.LoseEnergy (decision #500): nothing for 0 or less; PlayerCombatState.LoseEnergy keeps it between 0 and 999999999; no hooks, no event.
                var amount = Compile(loss.Amount);
                return args =>
                {
                    var lost = amount(in args);
                    if (lost <= 0m || !Who.IsPlayer(args.Owner)) return One(args.State);
                    var player = args.State.Player(args.Owner);
                    if (player == null) return One(args.State);
                    // Stopped at 0 while a take's exhausts give their energy after them all (decision #732): where that energy came among them matters.
                    if (player.Energy - lost < 0m && args.State.EnergyLossWatch == 1) args.State.EnergyLossWatch = 2;
                    var left = (int)Math.Clamp(player.Energy - lost, 0m, 999999999m);
                    if (left != player.Energy) args.State.MutablePlayer(args.Owner).Energy = left;
                    return One(args.State);
                };
            }
            case FlashStep flash:
            {
                // Its own Flash(): the flash log the play check reads (decision #199); the tabs read the acting log. One on a condition the
                // reader doesn't read is logged as unknown: it may flash or not, which only the play check asks.
                var unknown = flash.Unknown != null;
                return args =>
                {
                    args.State.LogFlash(Name, args.Owner, unknown);
                    return One(args.State);
                };
            }
            case GainStarsStep gainStars:
            {
                // One stars-gained event, as the game calls AfterStarsGained once (the simulator keeps no count of stars), carrying the stars it gives
                // for the game's log (decision #673: StarsModifiedEntry.Amount, what Radiate sums).
                var stars = Compile(gainStars.Amount);
                return args => Cause(args, CardEvent.StarsGained, 1, fires, amount: (int)stars(in args));
            }
            case ApplyPowerStep apply:
            {
                var amount = Compile(apply.Amount);
                var power = new PowerId(apply.Power);
                var target = apply.Target;
                var appliedBy = apply.By;
                var goesAtZero = apply.GoesAtZero;
                // The temporary power whose stat it lands as (decision #496), kept by the stat that landed.
                PowerId? temporary = apply.Temporary is { } temporaryPower ? new PowerId(temporaryPower) : null;
                return args =>
                {
                    var state = args.State;
                    var given = (int)amount(in args);
                    // PowerCmd.Apply of 0 does nothing (its first test: amount == 0m returns), so the model doesn't act (Rupture's Strength for a card
                    // that cost no HP). PowerCmd.ModifyAmount of itself (GoesAtZero) isn't Apply.
                    if (given == 0 && !goesAtZero) return One(state);
                    // A debuff by the game's type at the amount given (PowerModel.GetTypeForAmount: SimModels.IsDebuffAt), worked out as it runs: a
                    // counter that can go below 0 given less than 0 is one (Monologue's Strength taken back), a debuff that can't is a buff then.
                    var debuff = SimModels.IsDebuffAt(power, given);
                    // Its applier: its owner, or the creature its code names (the applier it keeps; no one).
                    var applier = appliedBy == null ? args.Owner : CreatureOf(in args, appliedBy);
                    if (fires) state.LogFired(Name, amount: 0, args.Owner);
                    // Inside a hit or a death, where hooks can't branch: it lands now, heard once that's over (SimEngine.ApplyInHit).
                    if (InHit(args.Hook))
                    {
                        switch (target)
                        {
                            case HookTarget.Owner:
                                SimEngine.ApplyInHit(state, applier, args.Owner, power, given, debuff, temporary);
                                if (goesAtZero && SimEngine.PowersOf(state, args.Owner) is var inHitLeft && inHitLeft.Has(power) && inHitLeft[power] <= 0) SimEngine.RemovePower(state, args.Owner, power);
                                break;
                            case HookTarget.PowerOwner or HookTarget.HitTarget or HookTarget.Added: SimEngine.ApplyInHit(state, applier, args.Target, power, given, debuff, temporary); break;
                            case HookTarget.Applier when ApplierOf(in args) is var appliedTo && appliedTo != Who.None: SimEngine.ApplyInHit(state, applier, appliedTo, power, given, debuff, temporary); break;
                            case HookTarget.Applier: break;
                            case HookTarget.AllEnemies:
                                foreach (var enemy in state.Targetable.ToList()) SimEngine.ApplyInHit(state, applier, enemy.Id, power, given, debuff, temporary);
                                break;
                            case HookTarget.LivingOpponents:
                                foreach (var enemy in state.Enemies.Where(enemy => enemy.Alive).ToList()) SimEngine.ApplyInHit(state, applier, enemy.Id, power, given, debuff, temporary);
                                break;
                            // A random enemy where nothing can branch: the one there, else not known.
                            case HookTarget.RandomEnemy:
                                var hittable = state.Targetable.ToList();
                                if (hittable.Count == 1) SimEngine.ApplyInHit(state, applier, hittable[0].Id, power, given, debuff, temporary);
                                else if (hittable.Count > 1) state.Unmodelled ??= $"{Name} puts {power.Name} on a random enemy inside a hit, where the simulator can't branch";
                                break;
                            default: throw new InvalidOperationException($"{Name}: no power on {target}");
                        }
                        return One(state);
                    }
                    // Each landing heard by the listeners (PowerCmd.Apply: Hook.AfterPowerAmountChanged), on each one's own creature in turn.
                    switch (target)
                    {
                        case HookTarget.Owner:
                        {
                            if (!goesAtZero) return SimEngine.ApplyAndTell(state, applier, args.Owner, power, given, debuff, temporary);
                            // Its own amount changed (PowerCmd.ModifyAmount): gone once it's at 0 or less, after its listeners heard it (ShouldRemoveDueToAmount).
                            var owner = args.Owner;
                            var changed = SimEngine.ApplyAndTell(state, applier, owner, power, given, debuff, temporary).ToList();
                            foreach (var branch in changed)
                                if (SimEngine.PowersOf(branch, owner) is var left && left.Has(power) && left[power] <= 0) SimEngine.RemovePower(branch, owner, power);
                            return changed;
                        }
                        case HookTarget.PowerOwner or HookTarget.HitTarget or HookTarget.Added: return SimEngine.ApplyAndTell(state, applier, args.Target, power, given, debuff, temporary);
                        // Who applied it (base.Applier: Covered's Intercept on its applier); no one, nothing (PowerCmd.Apply of a null target).
                        case HookTarget.Applier: return ApplierOf(in args) is var appliedTo && appliedTo != Who.None ? SimEngine.ApplyAndTell(state, applier, appliedTo, power, given, debuff, temporary) : One(state);
                        // The player who played the card (cardPlay.Card.Owner.Creature: Vital Spark's Tainted on whoever plays a Tainted card).
                        case HookTarget.PlayOwner: return args.Play is { } played ? SimEngine.ApplyAndTell(state, applier, played.Owner, power, given, debuff, temporary) : One(state);
                        // A loop's creature (the item each round: Tank's Guarded on each other living player of its side).
                        case HookTarget.Each: return SimEngine.ApplyAndTell(state, applier, args.Each, power, given, debuff, temporary);
                        // Every hittable enemy as the command starts; or every living one, hittable or not (a player's model's living opponents:
                        // Brimstone's), each as the lazy filter reaches it.
                        case HookTarget.AllEnemies or HookTarget.LivingOpponents:
                        {
                            IEnumerable<SimState> states = One(state);
                            foreach (var enemy in target == HookTarget.AllEnemies ? state.Targetable.ToList() : state.Enemies.Where(enemy => enemy.Alive).ToList())
                            {
                                var id = enemy.Id;
                                states = SimEngine.Then(states, branch => branch.Enemy(id) is { Alive: true } ? SimEngine.ApplyAndTell(branch, applier, id, power, given, debuff, temporary) : One(branch));
                            }
                            return states;
                        }
                        // A random hittable enemy (Rng.CombatTargets.NextItem(HittableEnemies): Countdown's Doom, decision #646): a branch per target, each
                        // its share; none to hit, nothing (its code's null test).
                        case HookTarget.RandomEnemy: return SimEngine.ApplyRandomAndTell(state, applier, power, given, debuff, temporary);
                        default: throw new InvalidOperationException($"{Name}: no power on {target}");
                    }
                };
            }
            case StoreFieldStep cardStore when Spec.Kind == ModelKind.Card:
            {
                // A card's own field (decision #503): onto the copy in its owner's hand the run is for. A copy elsewhere isn't followed by card: unknown.
                var value = Compile(cardStore.Value);
                var field = cardStore.Field;
                return args =>
                {
                    var stored = (int)value(in args);
                    var copy = HandCopy(in args);
                    if (copy == null)
                    {
                        args.State.Unmodelled ??= $"{Name}'s own hook stores {field} for a copy outside its owner's hand, which the simulator doesn't follow by card";
                        return One(args.State);
                    }
                    var fields = (copy.Fields ?? NamedCounts.Empty).With(field, stored, remove: stored == 0);
                    var player = args.State.MutablePlayer(args.Owner);
                    var cards = new List<TurnEndCard>(player.TurnEndCards);
                    cards[args.Copy - 1] = copy with { Fields = fields.Count > 0 ? fields : null };
                    player.TurnEndCards = cards;
                    return One(args.State);
                };
            }
            case StoreFieldStep store:
            {
                var value = Compile(store.Value);
                var key = FieldKey(store.Field);
                var field = store.Field;
                return args =>
                {
                    if (fires) args.State.LogFired(Name, amount: 0, args.Owner);
                    var stored = (int)value(in args);
                    if (args.Copy > 0) ListCopies(args.State, args.Owner);
                    SimEngine.SetField(args.State, args.Owner, args.Copy > 0 ? CopyFieldKey(args.Copy, field) : key, stored);
                    return One(args.State);
                };
            }
            // A number added to a set its own field keeps, the result unused (decision #763: Lullaby's AfterApplied marking the completion it's applied in).
            case KeepNumberStep keepNumber:
            {
                var add = Compile(keepNumber.Add);
                return args =>
                {
                    add(in args);
                    return One(args.State);
                };
            }
            // The power told kept in a list of its own (decision #494: Unsettling Lamp's DoubledPowers.Add(power)): one more of its class, where a test of the
            // list reads that class (KeepPowerStep.Read), in its fields (or its copy's).
            case KeepPowerStep keep:
            {
                var list = keep.List;
                var read = keep.Read.ToHashSet(StringComparer.Ordinal);
                return args =>
                {
                    if (!read.Contains(args.Power.Name)) return One(args.State);
                    var key = KeepPowerStep.KeyOf(list, args.Power.Name);
                    var fieldKey = args.Copy > 0 ? CopyFieldKey(args.Copy, key) : FieldKey(key);
                    SimEngine.SetField(args.State, args.Owner, fieldKey, SimEngine.FieldsOf(args.State, args.Owner)[fieldKey] + 1);
                    return One(args.State);
                };
            }
            // PowerCmd.Remove(this), PowerCmd.Decrement(this): the power, or the copy running the hook; each goes as PowerCmd.Remove takes it off
            // (its AfterRemoved told: SimEngine.RemovePower).
            // A creature added to or taken out of a list of another power's own data on a creature (decision #451: Covered's AddCoveredCreature on its
            // applier's Intercept): the list's count and how many times it holds that creature, in the holder's fields; a Remove of one it doesn't hold
            // does nothing (List.Remove). A power kept in copies keeps a list per copy, which isn't followed: unknown.
            case PowerListStep list:
            {
                var on = list.On;
                var item = list.Item;
                var holderPower = list.Power;
                var listName = list.List;
                var countKey = list.CountKey;
                var adds = list.Adds;
                return args =>
                {
                    var state = args.State;
                    var holder = CreatureOf(in args, on);
                    var member = CreatureOf(in args, item);
                    if (holder == Who.None || member == Who.None) return One(state);
                    if (SimModels.Get(holderPower) is ReadModel { HasCopies: true })
                    {
                        state.Unmodelled ??= $"{Name} changes a list of each copy of {holderPower}'s own";
                        return One(state);
                    }
                    var key = SimKeys.PerCreature(holderPower, listName, member);
                    var fields = SimEngine.FieldsOf(state, holder);
                    var held = fields[key];
                    if (adds) SimEngine.SetFields(state, holder, fields.With(key, held + 1).With(countKey, fields[countKey] + 1));
                    else if (held > 0) SimEngine.SetFields(state, holder, fields.With(key, held - 1).With(countKey, Math.Max(0, fields[countKey] - 1)));
                    return One(state);
                };
            }
            case RemovePowerStep { Powers: { } removed } removePowers:
            {
                var powers = removed.Select(PowerId.Of).ToArray();
                // Off another creature the code names (decision #454: Covered's applier's Intercept), none where there's none.
                var on = removePowers.On;
                return args =>
                {
                    var holder = on == null ? args.Owner : CreatureOf(in args, on);
                    if (holder == Who.None) return One(args.State);
                    if (fires) args.State.LogFired(Name, amount: 0, args.Owner);
                    foreach (var power in powers) SimEngine.RemovePower(args.State, holder, power);
                    return One(args.State);
                };
            }
            // Each instance of a power on the creatures of a list that a creature the code names applied (decision #454: Intercept's AfterRemoved): the
            // list first, then each off its creature (its AfterRemoved told), a copy of a power kept in copies on its own.
            case RemoveAppliedStep applied:
            {
                var power = PowerId.Of(applied.Power);
                var over = applied.Over;
                var appliedBy = applied.AppliedBy;
                return args =>
                {
                    var applier = CreatureOf(in args, appliedBy);
                    if (applier == Who.None) return One(args.State);
                    var model = SimModels.Get(power.Name) as ReadModel;
                    var listed = new List<(int Holder, int Copy)>();
                    foreach (var holder in ItemsOf(in args, over))
                    {
                        if (model is { HasCopies: true }) foreach (var copy in model.CopiesAppliedBy(args.State, holder, applier)) listed.Add((holder, copy));
                        else if (SimEngine.PowersOf(args.State, holder) is var powers && powers.Has(power) && DataCreature.In(powers.DataOf(power)) == applier) listed.Add((holder, 0));
                    }
                    if (listed.Count > 0 && fires) args.State.LogFired(Name, amount: 0, args.Owner);
                    foreach (var (holder, copy) in listed)
                    {
                        if (copy > 0) model!.RemoveCopy(args.State, holder, copy);
                        else SimEngine.RemovePower(args.State, holder, power);
                    }
                    return One(args.State);
                };
            }
            // An arrow of its own pulled out (decision #477: ArrowCmd.DislodgeArrow of this copy), back to its applier's player.
            case DislodgeArrowStep dislodge:
            {
                var arrows = dislodge.Arrows;
                return args =>
                {
                    if (fires) args.State.LogFired(Name, amount: 0, args.Owner);
                    SimEngine.DislodgeArrow(args.State, args.Owner, this, Math.Max(1, args.Copy), arrows);
                    return One(args.State);
                };
            }
            case RemovePowerStep:
                return args =>
                {
                    if (fires) args.State.LogFired(Name, amount: 0, args.Owner);
                    if (args.Copy > 0)
                    {
                        args.State.RemovedByItsHook = new RemovedPower(args.Owner, ThisPower, CopyOf(args.State, args.Owner, args.Copy).Amount) { Copy = args.Copy, Fields = SimEngine.FieldsOf(args.State, args.Owner) };
                        ChangeCopy(args.State, args.Owner, args.Copy, delta: null);
                    }
                    else
                    {
                        args.State.RemovedByItsHook = new RemovedPower(args.Owner, ThisPower, SimEngine.PowerOn(args.State, args.Owner, ThisPower));
                        SimEngine.RemovePower(args.State, args.Owner, ThisPower);
                    }
                    return One(args.State);
                };
            // PowerModel.SetAmount on itself (decision #574): its amount (a copy's, where it's kept in copies) set, no hook told; one set to none or less
            // (which the game keeps as a power at that amount) isn't followed.
            case SetAmountStep set:
            {
                var amount = Compile(set.Amount);
                return args =>
                {
                    var to = (int)amount(in args);
                    if (fires) args.State.LogFired(Name, amount: 0, args.Owner);
                    if (to <= 0) args.State.Unmodelled ??= $"{Name}'s amount set to {to}";
                    else if (args.Copy > 0) SetCopy(args.State, args.Owner, args.Copy, to);
                    else if (SimEngine.PowersOf(args.State, args.Owner) is var powers && powers.Has(ThisPower))
                        SimEngine.SetPowers(args.State, args.Owner, powers.With(ThisPower, to, powers.DataOf(ThisPower)));
                    return One(args.State);
                };
            }
            case DecrementPowerStep decrement:
                return args =>
                {
                    // PowerCmd.TickDownDuration: a power whose SkipNextDurationTick is set spends it instead of the tick.
                    if (decrement.TicksDuration && SimEngine.SpendsTickSkip(args.State, args.Owner, ThisPower)) return One(args.State);
                    if (fires) args.State.LogFired(Name, amount: 0, args.Owner);
                    // PowerCmd.ModifyAmount of itself by -1 (decision #633): its listeners told, after the hit where a hit's hooks can't branch, on
                    // this state where the hook's can't, else on each branch they make. A copy (The Bomb's, Toric Toughness's) the same, its own
                    // amount changed here.
                    var told = InHit(args.Hook) || args.Hook == HookName.AfterBlockBroken ? SimEngine.DecrementTold.AfterTheHit
                        : RunsHere(args.Hook, args.State) ? SimEngine.DecrementTold.Here : SimEngine.DecrementTold.OnEachBranch;
                    if (args.Copy == 0) return SimEngine.DecrementPower(args.State, args.Owner, ThisPower, told);
                    var changed = SimEngine.DecrementOffset(args.State, args.Owner, ThisPower, out var debuff);
                    if (changed != 0) ChangeCopy(args.State, args.Owner, args.Copy, delta: changed);
                    return SimEngine.TellDecrement(args.State, args.Owner, ThisPower, changed, debuff, told);
                };
            // A change to the card played (decision #218): its later plays in this card play see it.
            case UpgradeCardStep:
                return args =>
                {
                    SimEngine.UpgradeCardInPlay(args.State);
                    if (fires) args.State.LogFired(Name, amount: 0, args.Owner);
                    return One(args.State);
                };
            // Its owner's cards of a type or every one afflicted, or an affliction taken off them all (a loop over their cards: Smoggy's, decision #475;
            // Hex's, Ringing's and Tangled's, decision #478).
            case AfflictCardsStep afflict:
            {
                var (affliction, type) = (afflict.Affliction, afflict.Type);
                return args =>
                {
                    if (fires) args.State.LogFired(Name, amount: 0, args.Owner);
                    SimEngine.AfflictCards(args.State, args.Owner, affliction, type);
                    return One(args.State);
                };
            }
            // Replays on its owner's cards of a class (decision #903: Sword Sage's Sovereign Blades). No tab: the card shows its replays itself.
            case AddCardReplaysStep replays:
            {
                var amount = Compile(replays.Amount);
                return args =>
                {
                    SimEngine.AddReplaysToClass(args.State, args.Owner, replays.Card, (int)amount(in args));
                    return One(args.State);
                };
            }
            // The card a draw hook is told of afflicted (decision #891: Chains of Binding's Bound). No tab: the card shows its affliction itself.
            case AfflictDrawnCardStep afflictDrawn:
            {
                var affliction = afflictDrawn.Affliction;
                return args =>
                {
                    SimEngine.AfflictDrawnCard(args.State, args.Player, affliction);
                    return One(args.State);
                };
            }
            case ClearAfflictionsStep clear:
            {
                var affliction = clear.Affliction;
                return args =>
                {
                    SimEngine.ClearAfflictions(args.State, args.Owner, affliction);
                    return One(args.State);
                };
            }
            // Its owner's whole hand exhausted, each card in turn (a loop over its cards: Pael's Eye's, decision #486).
            case ExhaustHandStep:
                return args => SimEngine.ExhaustWholeHand(args.State, args.Owner);
            // The copy the hook runs for moving itself back to its owner's hand (decision #549: CardPileCmd.Add(this, PileType.Hand)).
            case ReturnToHandStep when Spec.Kind == ModelKind.Card:
                return args =>
                {
                    SimEngine.CopyToHand(args.State, args.Owner, args.PileCopy, args.Hook, Name);
                    return One(args.State);
                };
            // The copy the hook runs for playing itself (decision #553: CardCmd.AutoPlay(choiceContext, this, null), Howl from Beyond's).
            case AutoPlayItselfStep when Spec.Kind == ModelKind.Card:
                return args => SimEngine.CopyPlaysItself(args.State, args.Owner, args.PileCopy, Name);
            // The card a draw hook is told of playing at once from its drawer's hand (decision #718: Hellraiser's CardCmd.AutoPlay(choiceContext, card, null)).
            case AutoPlayDrawnStep:
                return args => SimEngine.AutoPlayDrawn(args.State, args.Player);
            // A random card of its owner's hand a filter lets through, played as their turn's auto-play phase starts (decision #756: Stampede's, Simpleton's
            // CardCmd.AutoPlay of their NextItem): none for an owner out of the fight (CardCmd.AutoPlay returns at its start for a dead owner).
            case AutoPlayFromHandStep fromHand:
            {
                var attacksOnly = fromHand.AttacksOnly;
                var cheapest = fromHand.Cheapest;
                return args => Who.IsPlayer(args.Owner) && args.State.TakesPart(args.Owner) ? SimEngine.AutoPlayFromHand(args.State, args.Owner, attacksOnly, cheapest) : One(args.State);
            }
            // A copy of the last card a question to the fight's log finds, played as their next turn starts (decision #910: History Course's).
            case AutoPlayLastPlayedStep lastPlayed:
            {
                var query = lastPlayed.Query;
                return args => Who.IsPlayer(args.Owner) ? SimEngine.AutoPlayLastPlayed(args.State, args.Owner, query) : One(args.State);
            }
            // The drawn card's cost set to a roll (decision #719: Confused's), a branch per cost where it's read.
            case RollDrawnCostStep roll:
            {
                var choices = roll.Choices;
                return args => SimEngine.RollDrawnCost(args.State, args.Player, choices);
            }
            // A card's own cost changed as it's drawn (decision #753: Kingly Kick's AddThisCombat(-1)), where it's read this turn.
            case ChangeDrawnCostStep changeDrawn:
            {
                var change = changeDrawn.Change;
                var amount = Compile(changeDrawn.Amount);
                return args => SimEngine.ChangeDrawnCost(args.State, args.Player, change, (int)amount(in args));
            }
            // A card in its owner's hand made free this turn (Mummified Hand's pick): it acts when another card in that hand costs something (the
            // card played's fact, read as it was played), on a card the game picks at random (SimEngine.FreeInHand).
            // A copy of the card played made into its owner's hand (Music Box's): it joins the hand (SimEngine.AddToHand, Ethereal: it exhausts as the
            // turn ends), then what reacts to a card made hears it, the copy's facts the card played's with its keywords (CardPileCmd.AddGeneratedCardToCombat).
            // A clone keeps the card's own keywords (CardModel.DeepCloneFields, both branches), so the copy is Ethereal where its code makes it so or the card
            // copied is (decision #812: Burning Sticks' copy of an Ethereal Skill exhausts as your turn ends). A card Ethereal only through a keyword pass
            // (Hex's) is copied with its affliction and not the pass's keyword, so its copy is Ethereal only while the pass makes it so (decision #819); one the
            // hook's code makes Ethereal (Music Box's ApplyKeyword) is Ethereal of its own.
            case MakeCopyStep copy:
            {
                var ethereal = copy.Ethereal;
                if (copy.OfEventCard)
                    return args =>
                    {
                        // A copy of the event's card (the card exhausted), as it is: its facts when the event knows them. One known by its type alone (a
                        // take's of one type) may be Ethereal or not: whether the copy exhausts as the turn ends isn't known.
                        if (fires) args.State.LogFired(Name, amount: 0, args.Owner);
                        if (!ethereal && args.State.EventCard is { EtherealUnread: true }) args.State.Unmodelled ??= CopiedEtherealUnread;
                        SimEngine.UnseenChanged(args.State, args.Owner); // a copy among the cards a teammate's hand could hold (decision #892)
                        SimEngine.AddToHand(args.State, args.Owner, count: 1, ethereal || args.State.EventCard?.Ethereal == true, type: args.State.EventCard?.Type ?? SimCardType.None,
                            byPasses: ethereal ? null : SimEngine.CopiedByPasses(args.State.EventCard));
                        var copied = args.State.EventCard is { } eventCard && ethereal && !eventCard.Ethereal ? eventCard with { Ethereal = true } : args.State.EventCard;
                        return SimEngine.ProcCardEvent(args.State, CardEvent.Generated, count: 1, args.Owner, onEach: SimEngine.TallyFor(Name, Tab, CardEvent.Generated, args.Owner), card: copied);
                    };
                return args =>
                {
                    var played = args.Play;
                    if (played == null) return One(args.State);
                    if (fires) args.State.LogFired(Name, amount: 0, args.Owner);
                    SimEngine.UnseenChanged(args.State, args.Owner);
                    SimEngine.AddToHand(args.State, args.Owner, count: 1, ethereal || played.Card.Ethereal, type: played.Card.Type, byPasses: ethereal ? null : SimEngine.CopiedByPasses(played.Card));
                    var made = ethereal && !played.Card.Ethereal ? played.Card with { Ethereal = true } : played.Card;
                    return SimEngine.ProcCardEvent(args.State, CardEvent.Generated, count: 1, args.Owner, onEach: SimEngine.TallyFor(Name, Tab, CardEvent.Generated, args.Owner), card: made);
                };
            }
            // Cards of a type made at random into its owner's hand (Calamity's): each joins the hand, then what reacts to a card made hears it, a card of
            // that type whose class is the roll's (CardPileCmd.AddGeneratedCardToCombat for each, in turn).
            case MakeRandomInHandStep random:
            {
                var count = Compile(random.Count);
                // Given Ethereal before it's made (Call of the Void's, decision #691): it joins the hand Ethereal and is heard as one.
                var madeEthereal = random.Ethereal;
                var card = new SimCard("", random.Type) { RandomClass = true, Ethereal = madeEthereal };
                var pool = random.Cards;
                // A roll that can give fewer cards than its count (decision #688: a first of it tested for null; #689: a roll of distinct cards) makes its
                // count only where its pool is sure to hold that many; elsewhere how many it makes isn't known.
                var upToPool = random.UpToPool;
                var runsShort = $"{Name}'s roll may find fewer cards than it asks for: how many cards its pool keeps in every run isn't read";
                return args =>
                {
                    var made = (int)count(in args);
                    if (made <= 0) return One(args.State);
                    // Its owner's character's pool where the simulation knows it (decision #694), every character's elsewhere.
                    var owners = OwnersPool(pool, in args);
                    if (upToPool && (owners is not { } rolled || rolled.Least < made))
                    {
                        args.State.Unmodelled ??= runsShort;
                        return One(args.State);
                    }
                    if (fires) args.State.LogFired(Name, amount: 0, args.Owner);
                    IEnumerable<SimState> states = new[] { args.State };
                    var owner = args.Owner;
                    var tally = SimEngine.TallyFor(Name, Tab, CardEvent.Generated, owner);
                    for (var i = 0; i < made; i++)
                        states = SimEngine.Then(states, branch =>
                        {
                            SimEngine.AddToHand(branch, owner, count: 1, ethereal: madeEthereal, entersTheFight: true);
                            return SimEngine.ProcCardEvent(branch, CardEvent.Generated, count: 1, owner, onEach: tally, card: card, pool: owners);
                        });
                    return states;
                };
            }
            case StunStep stun:
            {
                // Its stunned move's code (decision #307), compiled once and run on its owner as it acts in the enemy turn.
                SimStunnedMove? stunnedMove = null;
                if (stun.Move is { Count: > 0 } moveSteps)
                {
                    var compiledMove = CompileSteps(moveSteps, new List<HookStep>(), firstRound: false);
                    stunnedMove = new SimStunnedMove(Name, (state, owner) => RunSteps(compiledMove, new HookArgs { State = state, Owner = owner }));
                }
                var next = stun.NextMove;
                var nextOf = stun.NextMoveOf;
                var followsLast = stun.NextFollowsLast;
                return args =>
                {
                    // Creature.StunInternal: nothing on a dead creature; the game throws on a player (no player is ever given one: an enemy's power).
                    var enemy = args.State.Enemy(args.Owner);
                    if (enemy is not { Alive: true })
                    {
                        if (Who.IsPlayer(args.Owner)) args.State.Unmodelled ??= $"{Name} stuns a player, which the game's code doesn't do";
                        return One(args.State);
                    }
                    if (fires) args.State.LogFired(Name, amount: 0, args.Owner);
                    // Its next move can't transition away (one it must make once first): the stun changes nothing (decision #829).
                    if (!SimEngine.StunTakes(args.State, enemy)) return One(args.State);
                    // A move state its monster keeps, by its id as the creature was read (decisions #571, #930).
                    SimEngine.Stun(args.State.MutableEnemy(args.Owner)!, next ?? (nextOf != null ? enemy.Rules?.States?.GetValueOrDefault(nextOf) : null), stunnedMove, args.State.Forecasting);
                    if (followsLast) args.State.MutableEnemy(args.Owner)!.NextAfterStun = null;
                    return One(args.State);
                };
            }
            // Its owner's HP bar set to infinite or not (decision #718: Hardened Shell's, Waterfall Giant's), which Hellraiser's cap reads.
            case HpShownStep hpShown:
            {
                var infinite = hpShown.Infinite;
                return args =>
                {
                    if (args.State.Enemy(args.Owner) is { } enemy && enemy.HpShownInfinite != infinite) args.State.MutableEnemy(args.Owner)!.HpShownInfinite = infinite;
                    return One(args.State);
                };
            }
            case MonsterStateStep monsterState:
            {
                // Its owner's monster's own state (its field in the enemy's fields), where that monster's moves read it; a player or a pet has no monster.
                var value = Compile(monsterState.Value);
                var field = monsterState.Field;
                return args =>
                {
                    if (args.State.Enemy(args.Owner) is not { Alive: true }) return One(args.State);
                    if (fires) args.State.LogFired(Name, amount: 0, args.Owner);
                    var stored = (int)value(in args);
                    var enemy = args.State.MutableEnemy(args.Owner)!;
                    enemy.Fields = enemy.Fields.With(field, stored);
                    return One(args.State);
                };
            }
            case MakeIntoDrawStep make:
            {
                var into = Compile(make.For);
                var several = make.Count is { } howMany ? Compile(howMany) : null;
                // The card the created-card hooks hear (its class, type and tags), made once per class's step.
                var card = new SimCard(make.Card, make.Type) { Tags = make.Tags.ToHashSet() };
                var counts = Tab == TabKind.CardsMade;
                return args =>
                {
                    var player = (int)into(in args);
                    if (!Who.IsPlayer(player))
                    {
                        args.State.Unmodelled ??= $"{Name} makes a {make.Card} for a creature that isn't a player";
                        return One(args.State);
                    }
                    if (fires) args.State.LogFired(Name, amount: 0, args.Owner);
                    var count = several != null ? Math.Max(0, (int)several(in args)) : 1;
                    if (counts) args.State.LogAmount(Name, amount: count, args.Owner);
                    var creator = make.ByOwner ? args.Owner : Who.None;
                    // Inside a hit, where hooks can't branch: it joins the pile, and its hook hears it, once the hit is over (SimEngine.DrainPending).
                    if (InHit(args.Hook))
                    {
                        for (var i = 0; i < count; i++) args.State.Pending = args.State.Pending.Add(new PendingMade(player, make.Card, creator, card));
                        return One(args.State);
                    }
                    if (count == 1) return SimEngine.MadeIntoDrawPile(args.State, new PendingMade(player, make.Card, creator, card));
                    // Each made in turn, its created-card hooks before the next (CardPileCmd.AddGeneratedCardsToCombat).
                    var branches = new List<SimState> { args.State };
                    for (var i = 0; i < count; i++) branches = SimEngine.Then(branches, branch => SimEngine.MadeIntoDrawPile(branch, new PendingMade(player, make.Card, creator, card))).ToList();
                    return branches;
                };
            }
            case MakeIntoHandStep intoHand:
            {
                var into = Compile(intoHand.For);
                var count = Compile(intoHand.Count);
                // The card the created-card hooks hear (its class, type and tags), made once per step.
                var card = new SimCard(intoHand.Card, intoHand.Type) { Tags = intoHand.Tags.ToHashSet() };
                return args =>
                {
                    var player = (int)into(in args);
                    if (!Who.IsPlayer(player))
                    {
                        args.State.Unmodelled ??= $"{Name} makes a {intoHand.Card} for a creature that isn't a player";
                        return One(args.State);
                    }
                    var made = (int)count(in args);
                    if (made <= 0) return One(args.State);
                    // Inside a hit, where hooks can't branch: not followed (no model makes a card into a hand there).
                    if (InHit(args.Hook))
                    {
                        args.State.Unmodelled ??= $"{Name} makes a {intoHand.Card} into a hand inside a hit";
                        return One(args.State);
                    }
                    if (fires) args.State.LogFired(Name, amount: 0, args.Owner);
                    var creator = intoHand.ByOwner ? args.Owner : Who.None;
                    var tally = SimEngine.TallyFor(Name, Tab, CardEvent.Generated, creator);
                    var name = intoHand.Card;
                    IEnumerable<SimState> states = new[] { args.State };
                    // CardPileCmd.AddGeneratedCardToCombat for each in turn: the card joins the hand (or the discard pile when it's full), then
                    // Hook.AfterCardGeneratedForCombat hears it, for its creator. One made by someone else into the hand of the player whose play is under
                    // way is still a card the play made there, as the play audit counts the cards made into your piles whoever made them.
                    for (var i = 0; i < made; i++)
                        states = SimEngine.Then(states, branch =>
                        {
                            SimEngine.AddToHand(branch, player, count: 1, ethereal: false, made: name, entersTheFight: true);
                            if (creator != player && player == (branch.CurrentPlay?.Owner ?? Who.You)) branch.LogFired(SimKeys.PlayEvent(CardEvent.Generated));
                            return SimEngine.ProcCardEvent(branch, CardEvent.Generated, count: 1, creator, onEach: tally, card: card);
                        });
                    return states;
                };
            }
            case SpawnStep spawnStep:
            {
                var source = PowerId.Of(Name);
                var at = spawnStep.At;
                return args =>
                {
                    // CreatureCmd.Add as its owner dies: the next of the creatures its class's death adds (SimEnemy.Spawns, read from this code by the
                    // adapter), joining once the hit is over (SimEngine.Spawn: a branch per HP it can start with).
                    var enemy = args.State.Enemy(args.Owner);
                    if (args.Target != args.Owner || enemy == null)
                    {
                        args.State.Unmodelled ??= $"{Name} adds a creature other than as its owner, an enemy, dies";
                        return One(args.State);
                    }
                    // None read for a creature that joined in this simulation (SimEngine.Spawn and MoveSpawn give it its SimSpawn.Spawns, read by the
                    // adapter from the powers it joins with, decision #555; none where they couldn't be read or went too deep): what its death adds isn't
                    // known (decision #554). None read for one on the board (a state written without them): none added.
                    if (enemy.Spawns == null)
                    {
                        if (enemy.AddedBy != null) args.State.Unmodelled ??= $"{Name}: a creature {enemy.Name} that joined in the prediction adds one as it dies, whose creature isn't read";
                        return One(args.State);
                    }
                    // The next of the creatures this add adds (its code offset, decision #345: a round of a loop each its own); where none was read with
                    // its add (a state written without them), the next of its source's, the adds taken in turn.
                    var byAdd = enemy.Spawns.Any(spawn => spawn.Source == source && spawn.At != null);
                    var ordinal = 0;
                    foreach (var raised in args.State.Pending)
                        if (raised is PendingSpawn queued && queued.Dead == args.Owner && queued.Source == source && (!byAdd || queued.At == at)) ordinal++;
                    var pending = new PendingSpawn(args.Owner, source, ordinal, at);
                    if (pending.Of(enemy) is not { Unread: null })
                    {
                        args.State.Unmodelled ??= $"{Name}: a creature {enemy.Name}'s death adds isn't read";
                        return One(args.State);
                    }
                    args.State.Pending = args.State.Pending.Add(pending);
                    return One(args.State);
                };
            }
            case LoseMaxHpStep maxHpLoss:
            {
                var amount = Compile(maxHpLoss.Amount);
                var onOwner = maxHpLoss.Target == HookTarget.Owner;
                return args => SimEngine.LoseMaxHp(args.State, args.Owner, Name, onOwner ? args.Owner : args.Target, (int)amount(in args), label: OwnerLabel(in args));
            }
            case SetHpStep setHp:
            {
                var amount = Compile(setHp.Amount);
                if (setHp.CurrentOnly) return args => SetCurrentHp(in args, setHp.On == HookTarget.Added ? args.Target : args.Owner, (int)Math.Clamp(amount(in args), 0m, int.MaxValue));
                return args =>
                {
                    // CreatureCmd.SetMaxAndCurrentHp of its owner: its HP set; a dead one is alive again (its death told: a revive, SimEngine.Revive as
                    // CreatureCmd.Kill goes on). A player's is a gap the game's code doesn't reach.
                    var enemy = args.State.Enemy(args.Owner);
                    if (enemy == null)
                    {
                        args.State.Unmodelled ??= $"{Name} sets the HP of a creature that isn't an enemy";
                        return One(args.State);
                    }
                    var hp = (int)Math.Clamp(amount(in args), 0m, int.MaxValue);
                    if (args.State.Forecasting)
                    {
                        // A projection follows no one's HP (decision #308): an HP set lower is kept as a loss it didn't follow (decision #848).
                        args.State.LosesUnfollowed(args.Owner, enemy.Hp - hp);
                        return One(args.State);
                    }
                    enemy = args.State.MutableEnemy(args.Owner)!;
                    if (!enemy.Alive && hp > 0) enemy.Revived = true;
                    // CreatureCmd.SetMaxHp first (decision #816): Creature.SetMaxHpInternal sets the max (999999999 at most) and lowers the HP to it with
                    // nothing told; then CreatureCmd.SetCurrentHp tells the change it makes (decision #424), so a lower HP set this way is told nothing.
                    var maxHp = Math.Min(hp, 999999999);
                    var before = Math.Min(Math.Max(0, enemy.Hp), maxHp);
                    enemy.MaxHp = maxHp;
                    enemy.Hp = hp;
                    SimEngine.TellHpChanged(args.State, enemy.Id, hp - before);
                    return One(args.State);
                };
            }
            case SetMoveStep setMove:
            {
                var move = setMove.Move;
                var forced = setMove.Forced;
                return args =>
                {
                    // SetMoveImmediate(move, forceTransition: true) on its owner's monster: its next move is that one, as the adapter read it.
                    // None read (a state written without them): its move stays the one its intent shows.
                    var enemy = args.State.Enemy(args.Owner);
                    if (enemy is not { SetMoves: not null }) return One(args.State);
                    var moves = enemy.SetMoves;
                    if (!moves.TryGetValue(move, out var set) || set == null || set.IdOnly)
                    {
                        args.State.Unmodelled ??= $"{Name} sets {enemy.Name}'s move to its {move}, which isn't read";
                        return One(args.State);
                    }
                    // Not forced (Queen's Enrage: decision #427): only when its next move can transition away (MoveState.CanTransitionAway).
                    if (!forced)
                    {
                        var canTransition = enemy.CanTransitionAway;
                        if (canTransition == null)
                        {
                            args.State.Unmodelled ??= $"{Name} sets {enemy.Name}'s move to its {move} if its next move can transition away, which isn't known";
                            return One(args.State);
                        }
                        if (!canTransition.Value) return One(args.State);
                    }
                    SimEngine.SetMove(args.State.MutableEnemy(args.Owner)!, set);
                    return One(args.State);
                };
            }
            case KillEachStep killEach:
            {
                // DoomPower.DoomKill: each creature of the list (worked out once, as GetDoomedCreatures makes it) that isn't dead yet killed, then the
                // hook its code tells that list (Hook.AfterDiedToDoom), unless the list is empty. A projection follows no one's death (decision #308).
                if (killEach.Tells is { } told && told != HookName.AfterDiedToDoom) throw new InvalidOperationException($"{Name}: a kill that tells {told}, which the engine doesn't run");
                var over = killEach.Over;
                var where = killEach.Where == null ? null : Compile(killEach.Where);
                var tellsDoom = killEach.Tells == HookName.AfterDiedToDoom;
                return args =>
                {
                    var state = args.State;
                    // A projection follows no one's death (decision #308): each it may kill kept as an HP loss it didn't follow (decision #848), one
                    // whose test isn't known among them, the projection kept known (decision #849).
                    // The certain deaths among them (decision #909) come where its test holds as the board holds it, as the game's, and are told as its.
                    if (state.Forecasting)
                    {
                        var mayDie = MayBeKept(in args, over, where);
                        var dying = state.DiesForCertain == null ? new List<int>()
                            : Filtered(in args, over, where).Where(id => state.Enemy(id) is { } enemy && state.FollowsDeathOf(enemy)).ToList();
                        // One certain to die that the test only may hold for isn't killed here, nor kept as a loss: it dies later, or its death isn't followed.
                        mayDie.RemoveAll(id => state.Enemy(id) is { } enemy && state.FollowsDeathOf(enemy));
                        SimEngine.KillEach(state, mayDie);
                        if (dying.Count == 0) return One(state);
                        SimEngine.KillEach(state, dying);
                        if (tellsDoom) SimEngine.TellDiedToDoom(state, dying);
                        return One(state);
                    }
                    var killed = Filtered(in args, over, where);
                    if (killed.Count == 0) return One(state);
                    if (fires) state.LogFired(Name, amount: 0, args.Owner);
                    SimEngine.KillEach(state, killed);
                    if (tellsDoom) SimEngine.TellDiedToDoom(state, killed);
                    return One(state);
                };
            }
            case KillStep kill:
                return args =>
                {
                    // CreatureCmd.Kill of a player: all their HP, then a death prevention unless forced (SimEngine.KillPlayer).
                    if (Who.IsPlayer(args.Owner))
                    {
                        if (fires) args.State.LogFired(Name, amount: 0, args.Owner);
                        SimEngine.KillPlayer(args.State, args.Owner, kill.Forced);
                        return One(args.State);
                    }
                    // Of an enemy: it dies (its death told once the hit is over, as every death the engine follows), marked killed by its power even on
                    // the hit that already killed it, as the hand-written model had it (its tab).
                    var enemy = args.State.Enemy(args.Owner);
                    if (enemy == null) return One(args.State);
                    if (fires) args.State.LogFired(Name, amount: 0, args.Owner);
                    if (args.State.Forecasting && !args.State.FollowsDeathOf(enemy))
                    {
                        // A projection follows no one's death (decision #308) but a certain one (#909): kept as an HP loss it didn't follow (decision #848).
                        args.State.LosesUnfollowed(args.Owner, int.MaxValue);
                        return One(args.State);
                    }
                    enemy = args.State.MutableEnemy(args.Owner)!;
                    enemy.KilledByItsPower = true;
                    // CreatureCmd.Kill: all the HP it had is lost, told (decision #424).
                    var hpLeft = Math.Max(0, enemy.Hp);
                    enemy.Hp = 0;
                    SimEngine.TellHpChanged(args.State, enemy.Id, -hpLeft);
                    return One(args.State);
                };
            case EscapeStep:
                return args =>
                {
                    // CreatureCmd.Escape of an enemy alive (its powers gone, no death's hooks); a projection's later turns lose it too.
                    if (args.State.Enemy(args.Owner) is not { Alive: true }) return One(args.State);
                    if (fires) args.State.LogFired(Name, amount: 0, args.Owner);
                    SimEngine.Escape(args.State, new[] { args.Owner });
                    return One(args.State);
                };
            case FreeInHandStep:
                return args =>
                {
                    var played = args.Play;
                    if (played is not { Card.OthersInHandCost: true }) return One(args.State);
                    if (fires) args.State.LogFired(Name, amount: 0, args.Owner);
                    return SimEngine.FreeInHand(args.State, args.Owner, played.Card.HandId);
                };
            case ApplyKeywordStep keywordStep:
            {
                var keyword = keywordStep.Keyword;
                return args =>
                {
                    SimEngine.KeywordCardInPlay(args.State, keyword);
                    if (fires) args.State.LogFired(Name, amount: 0, args.Owner);
                    return One(args.State);
                };
            }
            default:
                throw new InvalidOperationException($"{Name}: no command for {step.GetType().Name}");
        }
    }

    /// <summary>
    /// Its owner's side (CombatState.GetTeammatesOf(base.Owner): Allies or Enemies, itself included): for a player's model every player in their
    /// order, then each one's pets while they live (Osty, Wuppy: the allies after the players), for an enemy's the living enemies.
    /// </summary>
    private static List<int> Teammates(SimState state, int owner)
    {
        return Who.IsEnemy(owner) ? LivingEnemies(state, owner, hittableOnly: false) : PlayersSide(state);
    }

    /// <summary>
    /// The living enemies (the hittable ones only, for CombatState.HittableEnemies), in order, each alive as a test asks it (LivesAsAsked): at the least
    /// HP a projection's enemies may hold, one a loss it didn't follow may have killed isn't among them (decision #857), unless it's the model's owner.
    /// </summary>
    private static List<int> LivingEnemies(SimState state, int owner, bool hittableOnly)
    {
        var living = new List<int>(state.Enemies.Count);
        foreach (var enemy in state.Enemies)
            if ((!hittableOnly || enemy.Hittable) && LivesAsAsked(state, owner, enemy)) living.Add(enemy.Id);
        return living;
    }

    /// <summary>
    /// An enemy alive as a model's test asks it (decision #857): at the least HP a projection's enemies may hold, one a loss it didn't follow may have
    /// killed isn't (SimState.AliveAsAsked), except the model's own owner, which lives wherever its hook runs: a dead creature's hooks aren't heard, and
    /// the projection, which runs them, shows what it does while it lives (decision #308). Poison's !base.Owner.IsDead before its tick and its
    /// decrement asks what the projection already took as given.
    /// </summary>
    private static bool LivesAsAsked(SimState state, int owner, SimEnemy enemy) => enemy.Id == owner ? enemy.Alive : state.AliveAsAsked(enemy);

    /// <summary>The players' side (CombatState.Allies): every player in their order, then each one's pets while they live.</summary>
    private static List<int> PlayersSide(SimState state)
    {
        var players = state.PlayerIds;
        var side = new List<int>(players.Length * 2);
        side.AddRange(players);
        foreach (var player in players)
            foreach (var kind in SidePets)
                if (state.Player(player)!.PetHp(kind) > 0) side.Add(Who.PetOf(player, kind));
        return side;
    }

    private static readonly PetKind[] SidePets = { PetKind.Osty, PetKind.Wuppy };

    /// <summary>
    /// The creatures a list of a model's code goes over, as the list is made (a foreach's items, a filtered list's: HookItems): the fight's players,
    /// its owner's side, the side whose turn is ending (none while no turn's end runs), the creatures the hook was told, or the hittable enemies.
    /// </summary>
    private static List<int> ItemsOf(in HookArgs args, HookItems over) => over switch
    {
        HookItems.Players => args.State.PlayerIds.ToList(),
        HookItems.Teammates => Teammates(args.State, args.Owner),
        HookItems.SideEnding => args.State.SideEnding switch
        {
            TurnSide.Enemies => LivingEnemies(args.State, args.Owner, hittableOnly: false),
            TurnSide.Players => PlayersSide(args.State),
            _ => new List<int>(),
        },
        HookItems.Told => args.Told?.ToList() ?? new List<int>(),
        HookItems.AttackHits => AttackResult.Hits(args.State.AttackResults),
        HookItems.HitResults => AttackResult.ReceiversOf(args.State.AttackResults, args.AttackHit),
        _ => LivingEnemies(args.State, args.Owner, hittableOnly: true),
    };

    /// <summary>
    /// A loop's or a list's item asked (decision #422): the item Each, the one around it Outer, and a hit of the attack the hit whose results HitResults
    /// goes over.
    /// </summary>
    private static HookArgs Into(in HookArgs args, HookItems over, int item) =>
        over == HookItems.AttackHits ? args with { Each = item, Outer = args.Each, AttackHit = item } : args with { Each = item, Outer = args.Each };

    /// <summary>
    /// The items of a list that pass its filter (asked of each with the item HookWho.Each, its tests asked afresh for each: none kept from another
    /// item's), in order, on the state given.
    /// </summary>
    private static List<int> Filtered(in HookArgs args, HookItems over, Evaluate? where)
    {
        var items = ItemsOf(in args, over);
        if (where == null) return items;
        var kept = new List<int>(items.Count);
        foreach (var item in items)
        {
            var asked = Into(in args, over, item) with { Asked = null };
            if (where(in asked) != 0m) kept.Add(item);
        }
        return kept;
    }

    /// <summary>The hook's owner is an enemy whose death the projection follows (decision #909: SimState.FollowsDeathOf).</summary>
    private static bool FollowsOwnersDeath(in HookArgs args) => args.State.Enemy(args.Owner) is { } enemy && args.State.FollowsDeathOf(enemy);

    /// <summary>
    /// The items of a list that pass its filter or whose test isn't known (Filtered, the simulation's unknown reason it had left as it was): a projection's
    /// kill of each (decision #849), where an item it may kill is kept as a loss not followed and a test it can't answer costs nothing more.
    /// </summary>
    private static List<int> MayBeKept(in HookArgs args, HookItems over, Evaluate? where)
    {
        var items = ItemsOf(in args, over);
        if (where == null) return items;
        var state = args.State;
        var unknownBefore = state.Unmodelled;
        var kept = new List<int>(items.Count);
        foreach (var item in items)
        {
            state.Unmodelled = null;
            var asked = Into(in args, over, item) with { Asked = null };
            if (HoldsAtEitherHp(where, in asked) || state.Unmodelled != null) kept.Add(item);
        }
        state.Unmodelled = unknownBefore;
        return kept;
    }

    /// <summary>
    /// Whether a projection's kill test holds (decision #851): as the board holds it, or at the least HP each enemy may hold by then, its losses the
    /// projection didn't follow taken off (SimState.EnemyHpLessUnfollowed). Doom 7 on an egg the projection has at 8 with a tick of 1 it didn't follow
    /// may kill it: the losses and the kill add up where neither alone reaches its HP. A test that isn't known there, where it was as the board holds it,
    /// is one that may hold; its reason isn't kept (the kill is one the projection doesn't follow: decision #849).
    /// </summary>
    private static bool HoldsAtEitherHp(Evaluate test, in HookArgs args)
    {
        var state = args.State;
        // Its comparisons don't take a split answer as unknown (AtEitherHp): here either end holding is a kill that may happen.
        if (state.AskedInsideAnHpRangeQuestion(ValueAsked, (test, args)) != 0m) return true;
        if (!state.AnyEnemyHpARange()) return false;
        var unknownBefore = state.Unmodelled;
        state.Unmodelled = null;
        try { return state.AskedLessUnfollowed(ValueAsked, (test, args with { Asked = null })) != 0m || state.Unmodelled != null; }
        finally { state.Unmodelled = unknownBefore; }
    }

    /// <summary>A value asked as a scoped question (SimState.AskedLessUnfollowed, AskedInsideAnHpRangeQuestion), kept once so asking it allocates nothing.</summary>
    private static readonly SimState.ScopedQuestion<(Evaluate Value, HookArgs Args), decimal> ValueAsked =
        static (SimState state, in (Evaluate Value, HookArgs Args) asked) => asked.Value(in asked.Args);

    /// <summary>
    /// A test or a value that reads what an HP loss a projection didn't follow can change (decisions #855, #857: ReadsTheHpRange), asked of a projection:
    /// as the board holds it, and again at the least HP each enemy may hold by then, its losses the projection didn't follow taken off and one they may
    /// have killed not alive (SimState.EnemyHpLessUnfollowed). Where the two answers differ, the step it decides isn't known (SimState.Unmodelled, with
    /// why), never taken as exact: Shriek's test on an enemy the projection has at 12, with 5 it didn't follow and an amount of 9; Magic Bomb's test that its
    /// applier lives, an enemy at 4 with 6 not followed. The answer as the board holds it is given. Each moves one way as the losses
    /// grow (an HP down, a creature alive until it dies, a count of the living down), so its two ends decide it. Not while a question around it asks the
    /// range itself (HoldsAtEitherHp: either end is a kill; another of these: its own ends decide it).
    /// </summary>
    private static decimal AtEitherHp(Evaluate value, in HookArgs args)
    {
        var state = args.State;
        if (!AsksTheHpRange(state)) return value(in args);
        var held = state.AskedInsideAnHpRangeQuestion(ValueAsked, (value, args));
        if (AtTheLeastHp(value, in args) != held) state.Unmodelled ??= WhyTheHpRangeSplits(state);
        return held;
    }

    /// <summary>
    /// An equality that reads what a loss not followed can change (decision #857), asked of a projection: each side moves from its value as the board
    /// holds it to its value at the least HP through every number between (an HP, a count of the living), so the answer is known only where the sides'
    /// ranges don't meet (never equal) or each is one number, the same (always equal). Where its two ends agree it may still differ between them: the
    /// hittable enemies' count is 3 held and 1 at the least, so "it's 2" is no at both ends and yes where one of the two that may have died has.
    /// </summary>
    private static decimal EqualAtEitherHp(bool equal, Evaluate left, Evaluate right, in HookArgs args)
    {
        var state = args.State;
        if (!AsksTheHpRange(state)) return (left(in args) == right(in args)) == equal ? 1m : 0m;
        var leftHeld = state.AskedInsideAnHpRangeQuestion(ValueAsked, (left, args));
        var rightHeld = state.AskedInsideAnHpRangeQuestion(ValueAsked, (right, args));
        var leftLeast = AtTheLeastHp(left, in args);
        var rightLeast = AtTheLeastHp(right, in args);
        var meet = Math.Max(leftHeld, leftLeast) >= Math.Min(rightHeld, rightLeast) && Math.Max(rightHeld, rightLeast) >= Math.Min(leftHeld, leftLeast);
        var oneNumber = leftHeld == leftLeast && rightHeld == rightLeast && leftHeld == rightHeld;
        if (meet && !oneNumber) state.Unmodelled ??= WhyTheHpRangeSplits(state);
        return (leftHeld == rightHeld) == equal ? 1m : 0m;
    }

    /// <summary>
    /// A test that reads what a loss not followed can change in a way its two ends don't decide (decision #858: ReadModel.EndsDontDecide), asked of a
    /// projection where some enemy has such a loss: not known, whatever its ends say. Two creatures' HP compared move apart as well as together (one
    /// enemy's losses, not the other's), and a list of the living filtered by HP gains a creature as its HP falls and loses it as it dies.
    /// </summary>
    private static decimal NotDecidedByItsEnds(Evaluate value, in HookArgs args)
    {
        var state = args.State;
        if (!AsksTheHpRange(state)) return value(in args);
        var held = state.AskedInsideAnHpRangeQuestion(ValueAsked, (value, args));
        state.Unmodelled ??= SimEngine.HpRangeCantTellATest;
        return held;
    }

    /// <summary>
    /// A test of the HP range asks it (decisions #855, #857, #923): where some living enemy lost HP a projection didn't follow or its HP is a roll, and no question around this
    /// one asks the range itself (SimState.HpRangeAskedAround) or is asking it at the least HP now (EnemyHpLessUnfollowed).
    /// </summary>
    private static bool AsksTheHpRange(SimState state) =>
        !state.EnemyHpLessUnfollowed && !state.HpRangeAskedAround && state.AnyEnemyHpARange();

    /// <summary>Why a test the HP range splits isn't known: the losses a projection didn't follow, or an HP that's a roll.</summary>
    private static string WhyTheHpRangeSplits(SimState state) => state.AnyEnemyLossNotFollowed() ? SimEngine.HpRangeSplitsATest : SimEngine.HpRollSplitsATest;

    /// <summary>
    /// A value an HP loss a projection didn't follow can change (decisions #855, #857): a creature's HP, whether it's alive or dead (but for the model's
    /// owner: LivesAsAsked), its block (none once dead), the hittable enemies' count, a power summed over the living opponents, and a count or the first of a list of the living (the hittable
    /// enemies, its side, the side whose turn is ending).
    /// </summary>
    internal static bool ReadsTheHpRange(HookValue value) => HookBound.Through(value) switch
    {
        // Its owner's life (base.Owner.IsDead) isn't: it lives wherever its hook runs (LivesAsAsked).
        HookFactValue { Fact: HookFact.CreatureHp or HookFact.CreatureAlive or HookFact.CreatureBlock or HookFact.HittableEnemyCount or HookFact.OpponentsPowerAmount } => true,
        HookCount { Over: var over } => OfTheLiving(over),
        HookFirst { Over: var over } => OfTheLiving(over),
        _ => false,
    };

    /// <summary>A list of a model's code made of the living (HookItems): the hittable enemies, its owner's side, the side whose turn is ending.</summary>
    private static bool OfTheLiving(HookItems over) => over is HookItems.HittableEnemies or HookItems.Teammates or HookItems.SideEnding;

    /// <summary>
    /// A comparison reads two different creatures' HP at once (decision #858): Owner.CurrentHp &lt; target.CurrentHp. A projection's losses not followed
    /// move each on its own, so its two ends (every enemy held, every enemy at its least) don't decide it. None of either branch's models does today;
    /// the read models' scan fails one a game update adds (ReadModelScanTests), and it's not known where the range is asked (EndsDontDecide).
    /// </summary>
    internal static bool ComparesTwoCreaturesHp(HookMath comparison) =>
        comparison.Operation is HookOperation.Equal or HookOperation.NotEqual or HookOperation.Less or HookOperation.LessOrEqual or HookOperation.Greater
            or HookOperation.GreaterOrEqual
        && ModelSpec.ValuesIn(comparison).OfType<HookFactValue>().Where(fact => fact.Fact == HookFact.CreatureHp).Select(fact => fact.Creature).Distinct().Count() > 1;

    /// <summary>
    /// Every comparison of a model's code that reads two different creatures' HP at once (decision #858: ComparesTwoCreaturesHp), wherever it is: a
    /// step's condition or amount, a return, a binding, a command, a payout. The read models' scan holds every class of the game to none
    /// (ReadModelScanTests).
    /// </summary>
    internal static IEnumerable<HookMath> ComparisonsOfTwoCreaturesHp(ModelSpec spec) =>
        spec.Values().Concat(spec.Hooks.SelectMany(program => program.Bound ?? Array.Empty<HookBinding>()).SelectMany(binding => ModelSpec.ValuesIn(binding.Value)))
            .OfType<HookMath>().Where(ComparesTwoCreaturesHp).Distinct();

    /// <summary>
    /// A value of the HP range whose two ends don't decide it (decision #858): a comparison of two creatures' HP (ComparesTwoCreaturesHp), or a count or
    /// the first of a list of the living filtered by HP (Doom's first doomed of its side), anywhere in it.
    /// </summary>
    internal static bool EndsDontDecide(HookValue value) => ModelSpec.ValuesIn(value).Any(inside => inside is HookMath math && ComparesTwoCreaturesHp(math)
        || inside is HookCount { Over: var counted, Where: { } countedWhere } && OfTheLiving(counted) && ReadsHp(countedWhere)
        || inside is HookFirst { Over: var first, Where: { } firstWhere } && OfTheLiving(first) && ReadsHp(firstWhere));

    /// <summary>A value of a list asked across the HP range where it reads it (ReadsTheHpRange: AtEitherHp, NotDecidedByItsEnds), else as it is.</summary>
    private static Evaluate OfTheRange(HookValue value, Evaluate evaluate)
    {
        if (!ReadsTheHpRange(value)) return evaluate;
        if (EndsDontDecide(value)) return (in HookArgs args) => NotDecidedByItsEnds(evaluate, in args);
        return (in HookArgs args) => AtEitherHp(evaluate, in args);
    }

    /// <summary>
    /// A filter reads a creature's HP: directly, or through a power's own question of it (Doom's list of the doomed asks each creature's DoomPower.IsOwnerDoomed,
    /// its HP against its amount), which may read it.
    /// </summary>
    private static bool ReadsHp(HookValue value) => ModelSpec.ValuesIn(value).Any(inside => inside is HookFactValue { Fact: HookFact.CreatureHp or HookFact.CreaturePowerTest });

    /// <summary>A value asked at the least HP each enemy may hold by now (decision #855: SimState.EnemyHpLessUnfollowed), its tests asked afresh.</summary>
    private static decimal AtTheLeastHp(Evaluate value, in HookArgs args) => args.State.AskedLessUnfollowed(ValueAsked, (value, args with { Asked = null }));

    /// <summary>
    /// An amount its code works out per card in its owner's hand (cards.Count * Block: Cloak Clasp's block, Obsidian Vice's damage): Incoming
    /// Damage's breakdown names it with the count, as "Cloak Clasp ×4" (the value's own factor, not the class: any model whose amount is so).
    /// </summary>
    private static bool PerHandCard(HookValue amount) => HookBound.Through(amount) is HookMath { Operation: HookOperation.Multiply } product
        && (product.Left is HookFactValue { Fact: HookFact.OwnerHandCount } || product.Right is HookFactValue { Fact: HookFact.OwnerHandCount });

    /// <summary>Its name in Incoming Damage's breakdown with the cards its amount counts ("Cloak Clasp ×4").</summary>
    private string PerCardLabel(in HookArgs args) => $"{SimEngine.Title(args.State, args.Owner, Name)} ×{args.State.Player(args.Owner)?.HandCount ?? 0}";

    /// <summary>
    /// CreatureCmd.SetCurrentHp of an enemy (decision #594: Fur Coat's 1 on a creature joining the fight): Creature.SetCurrentHpInternal sets it to no more
    /// than its max HP, which stays, and AfterCurrentHpChanged is told the new HP less the old where they differ. One whose HP is a roll (decision #593) has a
    /// known HP from here where the HP set is no more than the least it could hold, and its max HP still a roll: not known (null), so it's no longer marked
    /// a roll; the change told is a roll's. A projection follows no one's HP past its first enemy turn (decisions #308, #571).
    /// </summary>
    private IEnumerable<SimState> SetCurrentHp(in HookArgs args, int id, int hp)
    {
        var state = args.State;
        if (state.Forecasting && !state.FollowsEnemyHp)
        {
            // Past its first enemy turn a projection follows no one's HP (decision #571): an HP set lower is kept as a loss it didn't follow (decision #848).
            if (state.Enemy(id) is { } lowered) state.LosesUnfollowed(id, lowered.Hp - hp);
            return One(state);
        }
        var enemy = state.Enemy(id);
        if (enemy == null)
        {
            state.Unmodelled ??= $"{Name} sets the HP of a creature that isn't an enemy";
            return One(state);
        }
        if (!enemy.Alive || hp <= 0)
        {
            state.Unmodelled ??= $"{Name} sets the HP of {enemy.Name} to {hp}{(enemy.Alive ? "" : ", which is dead")}";
            return One(state);
        }
        if (enemy.MaxHp == null)
        {
            state.Unmodelled ??= $"{Name} sets the HP of {enemy.Name}, whose max HP isn't read";
            return One(state);
        }
        var maxHp = enemy.MaxHp.Value;
        // An HP set above the least its rolled max HP could be is a roll too.
        if (enemy.HpRolled && hp > maxHp && SimEngine.HpRollRead(state, enemy, $"{Name} sets it to no more than its max HP")) return One(state);
        var before = Math.Max(0, enemy.Hp);
        var set = Math.Min(hp, maxHp);
        enemy = state.MutableEnemy(id)!;
        enemy.Hp = set;
        // CreatureCmd.SetCurrentHp tells amount - num where they differ: what was asked, less what it had.
        if (hp != before) SimEngine.TellHpChanged(state, id, hp - before);
        if (state.Enemy(id) is { HpRolled: true })
        {
            enemy = state.MutableEnemy(id)!;
            enemy.HpRolled = false;
            enemy.MaxHp = null;
        }
        return One(state);
    }

    /// <summary>Its name in Incoming Damage's breakdown: an enemy's power by its enemy and its title ("Exploding Slime Explosive"), a player's by its title.</summary>
    private string OwnerLabel(in HookArgs args) =>
        args.State.Enemy(args.Owner) is { } enemy ? $"{enemy.Name} {SimEngine.Title(args.State, args.Owner, Name)}" : SimEngine.Title(args.State, args.Owner, Name);

    /// <summary>
    /// What it bound to the play in progress (its own data's Remove(cardPlay.Card, out amount)): taken out of the state into this run's slot;
    /// false (and 0) when nothing was bound.
    /// </summary>
    private bool Take(in HookArgs args)
    {
        var key = BoundKey(in args);
        var state = args.State;
        var bound = state.Bound.Has(key);
        if (args.Taken is { } taken) taken[0] = bound ? state.Bound[key] : 0;
        if (bound) state.Bound = state.Bound.Without(key);
        return bound;
    }

    /// <summary>How many card plays in progress it has bound (HookFact.BoundCount): its own key's entries among what's bound, whatever card play's.</summary>
    private int BoundCount(in HookArgs args)
    {
        var prefix = BoundOwnerKey(in args) + "#";
        var count = 0;
        foreach (var entry in args.State.Bound.Items)
            if (entry.Name.StartsWith(prefix, StringComparison.Ordinal)) count++;
        return count;
    }

    /// <summary>One of its own fields' key among its owner's (SimPlayer.Fields, SimEnemy.Fields): "Model.Field".</summary>
    public string FieldKey(string field) => Name + "." + field;

    /// <summary>One copy's own field's key among its owner's: "Model@copy.Field".</summary>
    public string CopyFieldKey(int copy, string field) => CopyKey(copy) + "." + field;

    /// <summary>
    /// What it binds to the card play in progress (its own data keyed by cardPlay.Card), by its owner (and the copy binding it) and that card play
    /// (SimCardPlay.Serial: a card played inside another binds and takes its own, decision #267).
    /// </summary>
    private string BoundKey(in HookArgs args) => SimKeys.Bound(BoundOwnerKey(in args), (args.Play ?? args.State.CurrentPlay)?.Serial ?? 0);

    /// <summary>Its own key among what's bound, whatever card play: "Model@owner" (or the copy's).</summary>
    private string BoundOwnerKey(in HookArgs args) => args.Copy > 0 ? SimKeys.Owned(CopyKey(args.Copy), args.Owner) : SimKeys.Owned(Name, args.Owner);

    /// <summary>
    /// Card events it causes (draws, energy), each through every listener; a draw or energy tab counts what they gave (decision #132), under its owner.
    /// <paramref name="player"/>: whose they are (a loop's player: Compost's energy for each), its owner by default.
    /// </summary>
    private IEnumerable<SimState> Cause(HookArgs args, CardEvent cardEvent, int count, bool fires, int? player = null, int? amount = null)
    {
        // None to draw or gain (Dark Embrace's amount × an Ethereal count of 0 as the turn ends): CardPileCmd.Draw and PlayerCmd.GainEnergy do nothing.
        if (count <= 0) return One(args.State);
        if (fires) args.State.LogFired(Name, amount: 0, args.Owner);
        var whose = player ?? args.Owner;
        if (player != null && !Who.IsPlayer(whose))
        {
            args.State.Unmodelled ??= $"{Name} gives a card event to a creature that isn't a player";
            return One(args.State);
        }
        // A death's or a hit's (AfterDamageReceived: Centennial Puzzle's draws): queued until the hit or action is over (SimEngine.Raise), as
        // the simulator can't branch inside a hit; a draw or energy tab
        // counts them as they come.
        if (InHit(args.Hook))
        {
            SimEngine.Raise(args.State, cardEvent, whose, count, source: SimEngine.TallyFor(Name, Tab, cardEvent, args.Owner) != null ? Name : null, amount: amount);
            return One(args.State);
        }
        return SimEngine.ProcCardEvent(args.State, cardEvent, count, whose, onEach: SimEngine.TallyFor(Name, Tab, cardEvent, args.Owner), amount: amount);
    }

    // ---- values

    /// <summary>The owners a value's key is made for once: the players (-1 to -4) and the enemies a fight can have.</summary>
    private const int FirstKeyedOwner = -4, KeyedOwners = 24;

    /// <summary>
    /// Its programs' bindings (decision #777), each compiled once as the model is made: a read of one calls it, working its value out each time it's read,
    /// as the value written there would be (no answer kept between reads). Only read after the model is made, so any thread may; null where it has none.
    /// </summary>
    private readonly Dictionary<HookBinding, Evaluate>? _bindings;

    private Evaluate Compile(HookValue value)
    {
        switch (value)
        {
            case HookBound bound:
                return bound.Binding is { } binding && _bindings is { } bindings && bindings.TryGetValue(binding, out var once) ? once : Compile(bound.Value);
            case HookConstant constant:
            {
                var number = constant.Value;
                return (in HookArgs _) => number;
            }
            case HookVar copyValue when Spec.Kind == ModelKind.Card && copyValue.Key == InHandValue:
            {
                // The value a card's OnTurnEndInHand deals (decision #505): the copy's own, carried on its TurnEndCard (Amount: read live from that copy, as a
                // Wither Aeonglass made stronger has it), its class's for a run for no copy in its owner's hand.
                var canonical = copyValue.Canonical;
                return (in HookArgs args) => HandCopy(in args) is { } copy ? copy.Amount : canonical;
            }
            case HookVar variable:
            {
                var key = variable.Key;
                var canonical = variable.Canonical;
                // Its key for each owner made once (a damage's math asks it on every hit: no string made per ask).
                var keys = Enumerable.Range(FirstKeyedOwner, KeyedOwners).Select(owner => $"{owner}:{Name}:{key}").ToArray();
                return (in HookArgs args) => SimEngine.VarValue(args.State,
                    args.Owner - FirstKeyedOwner is var at && at >= 0 && at < keys.Length ? keys[at] : $"{args.Owner}:{Name}:{key}", canonical);
            }
            case HookNot not:
            {
                var inner = Compile(not.Inner);
                return (in HookArgs args) => inner(in args) == 0m ? 1m : 0m;
            }
            // A true-or-false the reader doesn't read (decision #515): unknown from where it's asked, the game's default answer.
            case HookUnknown unknown:
            {
                var why = unknown.Why;
                return (in HookArgs args) =>
                {
                    args.State.Unmodelled ??= why;
                    return 1m;
                };
            }
            // A list of a pool's cards holds one (Crossbow's readOnlyList.Count == 0 before its roll, decision #690): where the pool keeps a card in every
            // run; unknown elsewhere, the answer that it holds.
            case HookPoolHolds holds:
            {
                var cards = holds.Cards;
                var why = $"{Name} tests that its pool holds a card: how many cards its pool keeps in every run isn't read";
                return (in HookArgs args) =>
                {
                    if (OwnersPool(cards, in args) is not { Least: >= 1 }) args.State.Unmodelled ??= why;
                    return 1m;
                };
            }
            // A card's type tested (card.Type == CardType.Status): of a card made whose class isn't read, what every card of its pool answers (decision #685).
            case HookMath { Operation: HookOperation.Equal or HookOperation.NotEqual, Left: HookFactValue { Fact: HookFact.CardType }, Right: HookConstant typed } typeTest:
            {
                var isType = TypeQuestion((SimCardType)(int)typed.Value);
                var equal = typeTest.Operation == HookOperation.Equal;
                var tested = (int)typed.Value;
                return (in HookArgs args) =>
                {
                    if (UnreadMadeCard(in args))
                    {
                        var passes = MadeCardPasses(args.State, isType, MadeTypeUnread);
                        return (passes != 0m) == equal ? 1m : 0m;
                    }
                    return ((int)CardTypeOf(in args) == tested) == equal ? 1m : 0m;
                };
            }
            // A comparison that reads what a loss a projection didn't follow can change (Shriek's target.CurrentHp <= base.Amount, Undying Sigil's dealer's HP
            // against its Doom, the hittable enemies' count): in a projection, asked at both ends of the range those losses leave (decisions #855, #857:
            // AtEitherHp), an equality across the numbers between them (EqualAtEitherHp), and one its ends don't decide not known there (decision #858).
            case HookMath { Operation: HookOperation.Equal or HookOperation.NotEqual or HookOperation.Less or HookOperation.LessOrEqual or HookOperation.Greater
                or HookOperation.GreaterOrEqual } comparison when ModelSpec.ValuesIn(comparison).Any(ReadsTheHpRange):
            {
                var left = Compile(comparison.Left);
                var right = Compile(comparison.Right);
                var compared = CompileMath(comparison.Operation, left, right);
                if (EndsDontDecide(comparison)) return (in HookArgs args) => NotDecidedByItsEnds(compared, in args);
                // A creature picked (the first of a list) is no number between two others: its two ends decide it, as a test's.
                if (comparison.Operation is HookOperation.Equal or HookOperation.NotEqual && !ModelSpec.ValuesIn(comparison).Any(inside => inside is HookFirst))
                {
                    var equal = comparison.Operation == HookOperation.Equal;
                    return (in HookArgs args) => EqualAtEitherHp(equal, left, right, in args);
                }
                return (in HookArgs args) => AtEitherHp(compared, in args);
            }
            case HookMath math:
                return CompileMath(math.Operation, Compile(math.Left), Compile(math.Right));
            case HookWays ways when GuardChain(ways) is var (guards, guarded, rest) && guards.Length > 0:
            {
                // A chain of guards (decision #538: Wah Hammer's `if (cardSource != this) return 1m; if (target == null) return 1m; if
                // (!target.HasPower<ImpaledPower>()) return 1m; return 2m;`): each way but the last a test with nothing else to it, all returning the same value,
                // the last taken whatever. Its value is that one where any guard holds, whatever order they're asked in, so a guard whose answer isn't known
                // (a fact that marks the simulation unknown as it answers: a card made at random's class) makes the value unknown only where no other guard
                // holds and the rest's value differs: the game's answer is the same either way there. The guards' tests are each asked once
                // (distinct places), so no answer kept from an unknown one is read again as known.
                var whens = guards.Select(Compile).ToArray();
                var last = Compile(rest);
                return (in HookArgs args) =>
                {
                    string? unknown = null;
                    var unknownHolds = false;
                    foreach (var when in whens)
                    {
                        var before = args.State.Unmodelled;
                        var holds = when(in args) != 0m;
                        if (before == null && args.State.Unmodelled is { } why)
                        {
                            unknown ??= why;
                            unknownHolds |= holds;
                            args.State.Unmodelled = null;
                            continue;
                        }
                        if (holds) return guarded;
                    }
                    var value = last(in args);
                    if (unknown == null || value == guarded) return value;
                    args.State.Unmodelled = unknown;
                    return unknownHolds ? guarded : value;
                };
            }
            case HookWays ways:
            {
                var compiled = ways.Ways.Select(way => (When: Compile(way.When), Value: Compile(way.Value))).ToArray();
                return (in HookArgs args) =>
                {
                    foreach (var (when, wayValue) in compiled)
                        if (when(in args) != 0m) return wayValue(in args);
                    return 0m;
                };
            }
            // Whether a creature lives (Magic Bomb's applier alive; its owner's isn't: LivesAsAsked), and any other value of the HP range read
            // outside a comparison: in a projection, asked at both ends of the range its losses not followed leave (decision #857: AtEitherHp).
            case HookFactValue fact when ReadsTheHpRange(fact):
            {
                var read = CompileFact(fact);
                return (in HookArgs args) => AtEitherHp(read, in args);
            }
            case HookFactValue fact:
                return CompileFact(fact);
            // A count of a list's creatures that pass its filter (Count(creatures, c => ...): Book Repair Knife's Fatal deaths), and the first that does
            // (First(GetDoomedCreatures(side)): Doom's first doomed of its side), as the list is now.
            // Of a list of the living, in a projection, asked at both ends of the range its losses not followed leave (decision #857), not known where they
            // don't decide it (decision #858: a list filtered by HP).
            case HookCount count:
            {
                var over = count.Over;
                var where = count.Where == null ? null : Compile(count.Where);
                Evaluate counted = (in HookArgs args) => Filtered(in args, over, where).Count;
                return OfTheRange(count, counted);
            }
            case HookFirst first:
            {
                var over = first.Over;
                var where = first.Where == null ? null : Compile(first.Where);
                Evaluate found = (in HookArgs args) => Filtered(in args, over, where) is { Count: > 0 } kept ? kept[0] : Who.None;
                return OfTheRange(first, found);
            }
            case HookTest test:
            {
                var inner = Compile(test.Test);
                var slot = _testSlots[test.At];
                return (in HookArgs args) =>
                {
                    var asked = args.Asked;
                    if (asked == null) return inner(in args);
                    if (asked[slot] == 0) asked[slot] = inner(in args) != 0m ? 1 : 2;
                    return asked[slot] == 1 ? 1m : 0m;
                };
            }
            // An orb's own field (its fields, or the value it is: Dark's _evokeVal is its EvokeVal), and its values as the game shows them.
            case HookField orbField when Spec.Kind == ModelKind.Orb:
            {
                var name = orbField.Field;
                if (_orbAliases.TryGetValue(name, out var aliased)) return (in HookArgs args) => OrbOf(in args) is { } orb ? OrbProperty(orb, aliased) : 0m;
                var start = _orbStarts.GetValueOrDefault(name);
                return (in HookArgs args) => OrbOf(in args) is { } orb && orb.Fields.Has(name) ? orb.Fields[name] : start;
            }
            case HookOrbProperty property:
            {
                var name = property.Property;
                return (in HookArgs args) => OrbOf(in args) is { } orb ? OrbProperty(orb, name) : 0m;
            }
            case HookSum sum:
            {
                // A counter loop's sum (decision #562): the term for each round, the round's counter HookFact.LoopRound.
                var before = Compile(sum.Before);
                var from = Compile(sum.From);
                var below = Compile(sum.Below);
                var term = Compile(sum.Term);
                return (in HookArgs args) =>
                {
                    var total = before(in args);
                    var end = below(in args);
                    for (var round = from(in args); round < end; round++)
                    {
                        var roundArgs = args with { Round = (int)round };
                        total += term(in roundArgs);
                    }
                    return total;
                };
            }
            case HookModifiedDamage modified:
            {
                // Hook.ModifyDamage as a value (decision #562): the amount through the damage pipeline on the target, from no dealer and no card.
                var target = modified.Target;
                var amount = Compile(modified.Amount);
                var props = Compile(modified.Props);
                return (in HookArgs args) => SimEngine.ModifyDamage(args.State, amount(in args),
                    new DamageCtx(Dealer: null, CreatureOf(in args, target), (SimProps)(int)props(in args), Card: null, Play: null), captured: null, modifiers: null);
            }
            case HookPreviewedHpLoss previewed:
            {
                // A poison tick's preview through the HP-loss pipeline (decision #761): its amount on the target as a preview, nothing told.
                var target = previewed.Target;
                var amount = Compile(previewed.Amount);
                var props = Compile(previewed.Props);
                return (in HookArgs args) => SimEngine.PreviewedHpLoss(args.State, amount(in args),
                    new DamageCtx(Dealer: null, CreatureOf(in args, target), (SimProps)(int)props(in args), Card: null, Play: null) { PoisonPreview = true });
            }
            case HookKeptAdd kept:
            {
                // A number added to a set its own field keeps, a bit per number (decision #763): 1 when the set didn't hold it. A number past the bits, or a
                // set the board couldn't read, is unknown (never a guess).
                var key = FieldKey(kept.Field);
                var name = kept.Field;
                var number = Compile(kept.Number);
                return (in HookArgs args) =>
                {
                    var at = args.Copy > 0 ? CopyFieldKey(args.Copy, name) : key;
                    var set = SimEngine.FieldsOf(args.State, args.Owner)[at];
                    var added = number(in args);
                    if (set == HookField.Undecided || added < 0 || added >= HookKeptAdd.Capacity || added != decimal.Truncate(added))
                    {
                        args.State.Unmodelled ??= $"{Name}'s set {name} kept a number the simulator doesn't keep ({added})";
                        return 0m;
                    }
                    var bit = 1 << (int)added;
                    if ((set & bit) != 0) return 0m;
                    if (args.Copy > 0) ListCopies(args.State, args.Owner);
                    SimEngine.SetField(args.State, args.Owner, at, set | bit);
                    return 1m;
                };
            }
            case HookOrbValue orbValue:
            {
                // OrbModel.ModifyOrbValue: Hook.ModifyOrbValue on the value, every listener's term in turn.
                var inner = Compile(orbValue.Base);
                return (in HookArgs args) => SimEngine.OrbValue(args.State, args.Orb, inner(in args));
            }
            case HookLocal local:
            {
                var slot = _localSlots[local.Name];
                return (in HookArgs args) => args.Locals?[slot] ?? 0m;
            }
            case HookField enchantmentField when Spec.Kind == ModelKind.Enchantment:
            {
                // Its own state through its card's plays (its owner's fields, under its card), from where the game had it as the card was played.
                var name = enchantmentField.Field;
                var canonical = enchantmentField.Canonical;
                return (in HookArgs args) =>
                {
                    var fields = SimEngine.FieldsOf(args.State, args.Owner);
                    var at = EnchantmentFieldKey(in args, name);
                    if (fields.Has(at)) return fields[at];
                    return args.Card?.Enchantment is { } enchantment && enchantment.Fields.Has(name) ? enchantment.Fields[name] : canonical;
                };
            }
            case HookField cardField when Spec.Kind == ModelKind.Card:
            {
                // A card's own field (decision #503: Regret's CardsInHand): the copy's in its owner's hand the run is for (TurnEndCard.Fields), where a new card
                // starts where it set none.
                var name = cardField.Field;
                var canonical = cardField.Canonical;
                return (in HookArgs args) => HandCopy(in args) is { Fields: { } fields } && fields.Has(name) ? fields[name] : canonical;
            }
            case HookField boardTest when boardTest.Field.StartsWith(HookField.BoardPrefix, StringComparison.Ordinal):
            {
                // A test of the run and its own state decided on the board (decision #594): as read there; not read, or not told, it's unknown.
                var key = FieldKey(boardTest.Field);
                var test = boardTest.Field[HookField.BoardPrefix.Length..];
                return (in HookArgs args) =>
                {
                    var fields = SimEngine.FieldsOf(args.State, args.Owner);
                    if (fields.Has(key) && fields[key] != HookField.Undecided) return fields[key];
                    args.State.Unmodelled ??= $"{Name}'s test {test} wasn't told on the board";
                    return 0m;
                };
            }
            case HookField field:
            {
                // Its state, or a copy's; one never stored is where a new instance starts (0, or a value's canonical one). A count a projection lowered by
                // draws it left out is the least it can be (its data how much higher: CountsDownWithoutActing, decision #874): read, it isn't known.
                var key = FieldKey(field.Field);
                var name = field.Field;
                var canonical = field.Canonical;
                return (in HookArgs args) =>
                {
                    var fields = RemovedCopy(in args)?.Fields ?? SimEngine.FieldsOf(args.State, args.Owner);
                    var at = args.Copy > 0 ? CopyFieldKey(args.Copy, name) : key;
                    if (!fields.TryGet(at, out var stored, out var higherBy)) return canonical;
                    if (higherBy != 0) args.State.Unmodelled ??= $"{Name}'s {name} counted draws a projection leaves out, and how many isn't known";
                    return stored;
                };
            }
            case HookHistory history:
            {
                var query = history.Query;
                var any = history.Any;
                return (in HookArgs args) =>
                {
                    // The owner's player's ledger (a player's model); anyone's entries are in every player's.
                    var player = Who.IsPlayer(args.Owner) ? args.Owner : query.Whose == HistoryWhose.Anyone ? Who.You : Who.None;
                    var count = player == Who.None ? null : SimEngine.HistoryCount(args.State, player, query, args.Play);
                    if (count == null)
                    {
                        args.State.Unmodelled ??= SimEngine.HistoryUnknown;
                        return 0m;
                    }
                    return any ? count > 0 ? 1m : 0m : count.Value;
                };
            }
            default:
                throw new InvalidOperationException($"{Name}: no value {value.GetType().Name}");
        }
    }

    /// <summary>
    /// A return that's a chain of guards (decision #538): every way but the last returns the same constant, the last is taken whatever, and no test place is
    /// asked in two guards or in a guard and the last way's value. The guards, their value and the last way's; no guards where it isn't one.
    /// </summary>
    private static (HookValue[] Guards, decimal Value, HookValue Last) GuardChain(HookWays ways)
    {
        var none = (Array.Empty<HookValue>(), 0m, (HookValue)new HookConstant(0));
        if (ways.Ways.Count < 2 || ways.Ways[^1].When is not HookConstant { Value: not 0m }) return none;
        var first = ways.Ways[0].Value as HookConstant;
        if (first == null) return none;
        var guarded = first.Value;
        var guards = new HookValue[ways.Ways.Count - 1];
        var places = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < guards.Length; i++)
        {
            if (ways.Ways[i].Value is not HookConstant { Value: var value } || value != guarded) return none;
            foreach (var place in ModelSpec.ValuesIn(ways.Ways[i].When).OfType<HookTest>().Select(test => test.At).Distinct(StringComparer.Ordinal))
                if (!places.Add(place)) return none;
            guards[i] = ways.Ways[i].When;
        }
        var rest = ways.Ways[^1].Value;
        if (ModelSpec.ValuesIn(rest).OfType<HookTest>().Any(test => places.Contains(test.At))) return none;
        return (guards, guarded, rest);
    }

    private static Evaluate CompileMath(HookOperation operation, Evaluate left, Evaluate right) => operation switch
    {
        HookOperation.Add => (in HookArgs args) => left(in args) + right(in args),
        HookOperation.Subtract => (in HookArgs args) => left(in args) - right(in args),
        HookOperation.Multiply => (in HookArgs args) => left(in args) * right(in args),
        HookOperation.Divide => (in HookArgs args) => right(in args) is var divisor && divisor != 0m ? left(in args) / divisor : 0m,
        HookOperation.Remainder => (in HookArgs args) => right(in args) is var divisor && divisor != 0m ? left(in args) % divisor : 0m,
        HookOperation.Equal => (in HookArgs args) => left(in args) == right(in args) ? 1m : 0m,
        HookOperation.NotEqual => (in HookArgs args) => left(in args) != right(in args) ? 1m : 0m,
        HookOperation.Less => (in HookArgs args) => left(in args) < right(in args) ? 1m : 0m,
        HookOperation.LessOrEqual => (in HookArgs args) => left(in args) <= right(in args) ? 1m : 0m,
        HookOperation.Greater => (in HookArgs args) => left(in args) > right(in args) ? 1m : 0m,
        HookOperation.GreaterOrEqual => (in HookArgs args) => left(in args) >= right(in args) ? 1m : 0m,
        HookOperation.And => (in HookArgs args) => left(in args) != 0m && right(in args) != 0m ? 1m : 0m,
        HookOperation.Min => (in HookArgs args) => Math.Min(left(in args), right(in args)),
        HookOperation.Max => (in HookArgs args) => Math.Max(left(in args), right(in args)),
        HookOperation.Power => (in HookArgs args) => (decimal)Math.Pow((double)left(in args), (double)right(in args)),
        _ => (in HookArgs args) => left(in args) != 0m || right(in args) != 0m ? 1m : 0m,
    };

    private Evaluate CompileFact(HookFactValue fact)
    {
        var named = fact.Of;
        switch (fact.Fact)
        {
            case HookFact.Amount when Spec.Kind == ModelKind.Enchantment:
                return (in HookArgs args) => args.Card?.Enchantment?.Amount ?? 0;
            case HookFact.PlayIsModelCard: return (in HookArgs args) => args.Card != null && ReferenceEquals(args.Play?.Card, args.Card) ? 1m : 0m;
            case HookFact.ModelCardTargets: return (in HookArgs args) => (int)(args.Card?.Targets ?? SimPlay.Target.None);
            case HookFact.PlayCardTargets: return (in HookArgs args) => (int)(args.Play?.Card.Targets ?? SimPlay.Target.None);
            case HookFact.Amount:
                // As it comes off (AfterRemoved), the amount it had: it's off its owner by then.
                return Spec.Kind == ModelKind.Power
                    ? (in HookArgs args) => args.Hook == HookName.AfterRemoved ? args.PowerAmount
                        : args.Copy > 0 ? RemovedCopy(in args)?.Amount ?? CopyOf(args.State, args.Owner, args.Copy).Amount
                        // Taken off by its own hook: the amount it had, as the game's instance keeps it (decision #400).
                        : args.State.RemovedByItsHook is { Copy: 0 } removed && removed.Owner == args.Owner && removed.Power == ThisPower && !SimEngine.PowersOf(args.State, args.Owner).Has(ThisPower)
                            ? removed.Amount
                        : SimEngine.PowerOn(args.State, args.Owner, ThisPower)
                    : (in HookArgs args) => SimEngine.RelicsOf(args.State, args.Owner)[ThisRelic];
            // Its amount as its owner's side's turn started (decision #585): the players' next turn's in a projection (PowersAsTurnStarted, set as it starts),
            // 0 for a power put on since; a copy of an instanced power, or anywhere the simulator didn't start that turn, unknown.
            case HookFact.AmountOnTurnStart when Spec.Kind == ModelKind.Power:
                return (in HookArgs args) =>
                {
                    if (args.Copy == 0 && args.State.PowersAsTurnStartedOf(args.Owner) is { } asStarted) return asStarted[ThisPower];
                    args.State.Unmodelled ??= AmountOnTurnStartUnread;
                    return SimEngine.PowerOn(args.State, args.Owner, ThisPower);
                };
            case HookFact.PlayIsOwners: return (in HookArgs args) => args.Play?.Owner == args.Owner ? 1m : 0m;
            case HookFact.CardType: return (in HookArgs args) => (int)CardTypeOf(in args);
            // Ethereal: the card drawn as its profile has it, the card played, or another event's card (one exhausted, made).
            case HookFact.CardEthereal: return (in HookArgs args) =>
            {
                // A card your pick took is Ethereal where its profile says so (Ethereal where it fades, a keyword pass's included: SimEngine.PickedCard); one known
                // by its type alone (a take of one type, your hand's cards not read: SimCard.EtherealUnread) may be or not (decision #817).
                if (!IsDrawHook(args.Hook) && IsCardEventHook(args.Hook) && args.State.EventCard is { Picked: true, Ethereal: false, EtherealUnread: true }) args.State.Unmodelled ??= PickedEtherealUnread;
                return (IsDrawHook(args.Hook) ? args.State.DrawnCard?.Ethereal
                    : IsCardEventHook(args.Hook) ? args.State.EventCard?.Ethereal : IsCostHook(args.Hook) ? args.Costed?.Card.Ethereal : args.Play?.Card.Ethereal) == true ? 1m : 0m;
            };
            // A cost hook's card (SimEngine.HandCost): its cost so far, its pile.
            case HookFact.CostSoFar: return (in HookArgs args) => args.CostSoFar;
            case HookFact.CardPile: return (in HookArgs args) => (int)(args.Costed?.Pile ?? SimCardPile.Other);
            case HookFact.CardEnergy: return (in HookArgs args) => args.Play?.Card.Energy ?? 0;
            case HookFact.CardDupe: return (in HookArgs args) => args.Play?.Card.Dupe == true ? 1m : 0m;
            // An auto-play pays nothing (CardCmd.AutoPlay: no SpendResources), so its StarsSpent is 0 (Beat Down's Guiding Star sets off no Black Hole).
            case HookFact.PlayStars: return (in HookArgs args) => args.Play is { AutoPlay: false } play ? play.Card.Stars : 0;
            // The melodies (decision #759): the play's own gain as it started (its bit of FirstThisTurn), what the owner's player holds now.
            case HookFact.PlayGainsMelody:
            {
                var bit = SimKeys.FirstOfMelody(EnumNames.Parse<SimCardTag>(fact.Of!));
                return (in HookArgs args) => args.Play is { } gaining && (gaining.FirstThisTurn & bit) != 0 ? 1m : 0m;
            }
            case HookFact.HoldsMelody:
            {
                var melody = EnumNames.Parse<SimCardTag>(fact.Of!);
                return (in HookArgs args) => args.State.Player(args.Owner) is { } holder && SimKeys.HoldsMelody(holder.Turn, melody) ? 1m : 0m;
            }
            case HookFact.MelodyCount: return (in HookArgs args) => args.State.Player(args.Owner) is { } holder ? SimKeys.MelodyCount(holder.Turn) : 0m;
            // The completion of the three melodies (decision #763): the card played's as it started, or the owner's player's now; -1 for none.
            case HookFact.MelodyCompletion when fact.Of == "Play": return (in HookArgs args) => args.Play?.MelodyCompletion ?? -1m;
            case HookFact.MelodyCompletion: return (in HookArgs args) => args.State.Player(args.Owner) is { } completer ? SimKeys.MelodyCompletion(completer.Turn) ?? -1m : -1m;
            case HookFact.PoisonPreview: return (in HookArgs args) => args.Damage is { PoisonPreview: true } ? 1m : 0m;
            case HookFact.PlayIsLast: return (in HookArgs args) => args.Play is { } last && last.PlayIndex == last.PlayCount - 1 ? 1m : 0m;
            case HookFact.PlayIsAutoPlay: return (in HookArgs args) => args.Play is { AutoPlay: true } ? 1m : 0m;
            // The card play the hook names (a play hook's, a block's or damage's: HookArgs.Play, none for a gain from no play), by its identity (decision #269).
            case HookFact.PlaySerial: return (in HookArgs args) => args.Play?.Serial ?? 0;
            case HookFact.Dread: return (in HookArgs args) => args.State.Dread ? 1m : 0m;
            case HookFact.HitCardPlaySerial:
                return (in HookArgs args) => args.Hit?.Card is { } card && args.State.CurrentPlay is { } play && ReferenceEquals(play.Card, card) ? play.Serial : 0;
            case HookFact.BlockModified: return (in HookArgs args) => args.BlockModified;
            // The energy the card played spent: an auto-play pays nothing (CardCmd.AutoPlay's EnergySpent = 0); a play from the hand its cost as it's played.
            case HookFact.PlayEnergySpent: return (in HookArgs args) => args.Play is { AutoPlay: false } play ? play.Card.Energy : 0;
            // A card's block, its enchantment, its enchantment's block, whether it's upgraded and whether it costs X: the card played's, or the damage's or
            // block's card's (Of "Source"). Upgraded as the plays before left it: once upgraded, a card is its upgraded copy (decision #218).
            case HookFact.CardGainsBlock or HookFact.CardEnchanted or HookFact.EnchantmentGainsBlock or HookFact.CardUpgraded or HookFact.CardCostsX:
            {
                var source = named == "Source";
                var asked = fact.Fact;
                return (in HookArgs args) =>
                {
                    var card = source ? args.Damage?.Card ?? args.Block?.Card : args.Play?.Card;
                    return (asked switch
                    {
                        HookFact.CardGainsBlock => card?.GainsBlock,
                        HookFact.CardEnchanted => card?.Enchanted,
                        HookFact.CardUpgraded => card?.Upgraded,
                        HookFact.CardCostsX => card?.CostsX,
                        _ => card?.EnchantmentGainsBlock,
                    }) == true ? 1m : 0m;
                };
            }
            // As the plays before left it: once upgraded, the card in play is its upgraded copy (decision #218).
            case HookFact.CardUpgradable: return (in HookArgs args) => args.Play?.Card.Upgradable == true ? 1m : 0m;
            case HookFact.CardStarCostX: return (in HookArgs args) => args.Play?.Card.StarCostX == true ? 1m : 0m;
            case HookFact.HpLostSoFar: return (in HookArgs args) => args.HpLost;
            // PowerCmd.Apply's scaling for the players (decision #234): the amount it's given, the players, the fight's scaling.
            case HookFact.ScaledAmount: return (in HookArgs args) => args.PowerAmount;
            case HookFact.PlayerCount: return (in HookArgs args) => 1 + args.State.Teammates.Count;
            case HookFact.EncounterScaling:
                return (in HookArgs args) =>
                {
                    if (args.State.EncounterScaling is { } scaling) return scaling;
                    args.State.Unmodelled ??= "the fight's multiplayer scaling isn't read: a power scaled for the players can't be worked out";
                    return 1m;
                };
            case HookFact.CausedByEthereal: return (in HookArgs args) => args.Hook == HookName.AfterCardExhausted && args.State.EtherealNow ? 1m : 0m;
            // No simulation makes the hand's draw as a turn starts (decision #306): a simulated draw is never it (decision #871).
            case HookFact.HandDraw: return (in HookArgs args) => 0m;
            // A pile change no simulation runs the hooks of (they act outside fights, decision #878): never one into the deck where one is asked.
            case HookFact.MovedIntoTheDeck: return (in HookArgs args) => 0m;
            case HookFact.CardTag:
            {
                var tag = EnumNames.Parse<SimCardTag>(named!);
                // The costed card's for a cost or keyword pass (SimCostedCard: its tags as read, SimReaders.CostedFacts), the card drawn's for a draw hook
                // (its profile's: SimDrawCard.Tags, the tags the board's listeners ask), else the card played's.
                return (in HookArgs args) =>
                {
                    if (IsDrawHook(args.Hook))
                    {
                        if (args.State.DrawnCard is { } drawn) return drawn.HasTag(tag) ? 1m : 0m;
                        args.State.Unmodelled ??= DrawnTagUnread;
                        return 0m;
                    }
                    return (IsCostHook(args.Hook) ? args.Costed?.Card : args.Play?.Card)?.Is(tag) == true ? 1m : 0m;
                };
            }
            case HookFact.EventIsOwners: return (in HookArgs args) => args.Player == args.Owner ? 1m : 0m;
            case HookFact.CardAffliction:
            {
                // The card played's affliction, by the simulator's name for its class (SimCard.Affliction).
                var affliction = EnumNames.TryParse<SimAffliction>(named, out var parsed) ? parsed : throw new InvalidOperationException($"{Name}: no affliction {named}");
                // A card played, auto-played or costed, as the simulation has it: a loop of a model's code may have afflicted its owner's cards (decisions
                // #475, #478: Tangled's Entangled Attacks cost more once it's applied).
                return (in HookArgs args) => (IsCostHook(args.Hook) ? args.Costed is { } costed ? SimEngine.AfflictionOf(args.State, costed.Owner, costed.Card) : null
                    : args.Play is { } play ? SimEngine.AfflictionOf(args.State, play.Owner, play.Card) : null) == affliction ? 1m : 0m;
            }
            case HookFact.CardIs:
            {
                // The card played (a play hook's: cardPlay.Card is Soul), or the event's card; a card made at random has a class only its roll knows, so
                // a card made whose class isn't read asks the pool it's drawn from, as the ledger does (decision #685: no colorless card is a Sadness).
                var isClass = ClassQuestion(named!);
                return (in HookArgs args) =>
                {
                    if (UnreadMadeCard(in args)) return MadeCardPasses(args.State, isClass, $"{Name} tests the class of a card made at random");
                    var card = IsPlayHook(args.Hook) ? args.Play?.Card : args.State.EventCard;
                    if (card is { RandomClass: true }) args.State.Unmodelled ??= $"{Name} tests the class of a card made at random";
                    if (card is { Picked: true }) args.State.Unmodelled ??= PickedClassUnread;
                    return card?.Name == named ? 1m : 0m;
                };
            }
            case HookFact.SourceCardIs:
                return (in HookArgs args) => (args.Damage?.Card ?? args.Block?.Card)?.Name == named ? 1m : 0m;
            case HookFact.SourceCardTag:
            {
                var sourceTag = EnumNames.Parse<SimCardTag>(named!);
                return (in HookArgs args) => (args.Damage?.Card ?? args.Block?.Card)?.Is(sourceTag) == true ? 1m : 0m;
            }
            case HookFact.OwnersTurn: return (in HookArgs args) => Who.IsPlayer(args.Owner) != args.State.EnemiesSideNow ? 1m : 0m;
            case HookFact.EnemiesTurn: return (in HookArgs args) => args.State.EnemiesSideNow ? 1m : 0m;
            case HookFact.OrbIsOwners: return (in HookArgs args) => args.Orb.Player == args.Owner ? 1m : 0m;
            case HookFact.OrbIs:
            {
                var kind = EnumNames.Parse<OrbKind>(named!);
                return (in HookArgs args) => args.Orb.Kind == kind ? 1m : 0m;
            }
            case HookFact.PropsHave:
            {
                // The game's flag by its name (ValueProp's and SimProps' numbers are the same, but the name is what the reader checked).
                var flag = EnumNames.TryParse<SimProps>(named, out var parsedFlag) && parsedFlag != SimProps.None ? parsedFlag : throw new InvalidOperationException($"{Name}: no props flag {named}");
                return (in HookArgs args) => (args.Damage?.Props ?? args.Block?.Props ?? args.Hit?.Props ?? args.Attack?.Props)?.HasFlag(flag) == true ? 1m : 0m;
            }
            // An attack (decision #228): its id, the one under way, its card's and a damage's card's identity, whether it's a card's.
            case HookFact.AttackId: return (in HookArgs args) => args.Attack?.Id ?? 0;
            case HookFact.CurrentAttack: return (in HookArgs args) => args.State.CurrentAttack;
            case HookFact.AttackCardId: return (in HookArgs args) => args.Attack?.Card?.HandId ?? 0;
            case HookFact.SourceCardId: return (in HookArgs args) => (args.Damage?.Card ?? args.Hit?.Card)?.HandId ?? 0;
            case HookFact.AttackFromCard: return (in HookArgs args) => args.Attack?.Card != null ? 1m : 0m;
            // The attack's first result on a creature (decision #421: SimState.AttackResults, what its hits left so far, the attack's own once it's done).
            case HookFact.AttackResultOn or HookFact.AttackUnblockedOn:
            {
                var creature = CreatureNamed(fact);
                var unblocked = fact.Fact == HookFact.AttackUnblockedOn;
                return (in HookArgs args) => AttackResult.FirstOn(args.State.AttackResults, CreatureOf(in args, creature)) is { } first ? unblocked ? first.Unblocked : 1m : 0m;
            }
            // The hit being asked's result on a creature (decision #422: an AttackHits item's results), the HP it took past block.
            case HookFact.HitUnblockedOn:
            {
                var creature = CreatureNamed(fact);
                return (in HookArgs args) => AttackResult.OfHitOn(args.State.AttackResults, args.AttackHit, CreatureOf(in args, creature)) is { } result ? result.Unblocked : 0m;
            }
            case HookFact.CreatureHpShownInfinite:
            {
                var shown = CreatureNamed(fact);
                return (in HookArgs args) => args.State.Enemy(CreatureOf(in args, shown)) is { HpShownInfinite: true } ? 1m : 0m;
            }
            case HookFact.CreatureIsPet:
            {
                var creature = CreatureNamed(fact);
                return (in HookArgs args) => CreatureOf(in args, creature) is var id && Who.IsPet(id) && Who.PetKindOf(id) == PetKind.Osty ? 1m : 0m;
            }
            case HookFact.CreatureMonsterIs:
            {
                // An enemy's monster class (SimEnemy.Monster); no player or pet is a monster of a class a power's code names.
                var creature = CreatureNamed(fact);
                return (in HookArgs args) =>
                {
                    var enemy = args.State.Enemy(CreatureOf(in args, creature));
                    if (enemy == null) return 0m;
                    // One whose class a roll decided (decision #598): unknown, with why.
                    if (enemy.ClassRolled) args.State.Unmodelled ??= $"{Name} asks whether {enemy.Name} is a {named}, which a roll decided";
                    return enemy.Monster == named ? 1m : 0m;
                };
            }
            case HookFact.NextMoveIs:
            {
                // Its own monster's next move against the move its property holds (decision #427), both by id: the next move as the game had it or a hook set
                // it (SimEnemy.NextMoveId), the property's as the adapter read it (SimEnemy.SetMoves); unknown where either isn't.
                var property = named;
                return (in HookArgs args) =>
                {
                    var enemy = args.State.Enemy(args.Owner);
                    if (enemy == null) return 0m;
                    if (enemy.NextMoveId is { } next && enemy.SetMoves?.GetValueOrDefault(property ?? "") is { Id: { } held }) return next == held ? 1m : 0m;
                    args.State.Unmodelled ??= $"{Name} asks whether {enemy.Name}'s next move is its {property}, which isn't known";
                    return 0m;
                };
            }
            case HookFact.HitFullyBlocked: return (in HookArgs args) => args.Hit?.FullyBlocked == true ? 1m : 0m;
            case HookFact.FightEnding: return (in HookArgs args) => SimEngine.FightEnding(args.State) ? 1m : 0m;
            case HookFact.CreatureDeathSetsOffFatal:
            {
                // A player's death sets off no Fatal a model counts here (Book Repair Knife counts enemies alone); an enemy's is its powers' answer, read
                // by the adapter or, where one isn't a constant, asked of it now (SimEngine.DeathSetsOffFatal: decision #622), unknown where one couldn't be.
                var creature = CreatureNamed(fact);
                return (in HookArgs args) =>
                {
                    var enemy = args.State.Enemy(CreatureOf(in args, creature));
                    if (enemy == null) return 1m;
                    if (SimEngine.DeathSetsOffFatal(args.State, enemy) is { } fatal) return fatal ? 1m : 0m;
                    args.State.Unmodelled ??= $"{Name} asks whether {enemy.Name}'s death sets off Fatal, which its powers' code doesn't say as the fight stands";
                    return 1m;
                };
            }
            case HookFact.CreaturePowerTest:
            {
                // A power's own question for the creature that has it (DoomPower.IsOwnerDoomed), from that power's read model: 0 without the power.
                var creature = CreatureNamed(fact);
                var split = named!.LastIndexOf('.');
                var power = new PowerId(named[..split]);
                var question = named[(split + 1)..];
                return (in HookArgs args) =>
                {
                    var id = CreatureOf(in args, creature);
                    if (!SimEngine.PowersOf(args.State, id).Has(power)) return 0m;
                    if (SimModels.Get(power.Name) is ReadModel { } model && model.Answers(question, args.State, id) is { } answer) return answer ? 1m : 0m;
                    args.State.Unmodelled ??= $"{Name} asks {power.Name}'s {question}, which isn't read from its code";
                    return 0m;
                };
            }
            case HookFact.CreatureId:
            {
                var creature = CreatureNamed(fact);
                return (in HookArgs args) => CreatureOf(in args, creature);
            }
            case HookFact.OrbValueSoFar: return (in HookArgs args) => args.OrbValue;
            case HookFact.TriggerCountSoFar: return (in HookArgs args) => args.TriggerCount;
            case HookFact.OrbIsFront: return (in HookArgs args) => args.Orb.Index == 0 ? 1m : 0m;
            case HookFact.HittableEnemyCount:
                return (in HookArgs args) =>
                {
                    var count = 0;
                    // At the least HP a projection's enemies may hold, one a loss it didn't follow may have killed isn't counted (decision #857).
                    foreach (var enemy in args.State.Enemies) if (enemy.Hittable && LivesAsAsked(args.State, args.Owner, enemy)) count++;
                    return count;
                };
            case HookFact.OpponentsPowerAmount:
            {
                // GetOpponentsOf(owner) where alive: the living players and their living pets for an enemy, the living enemies for a player.
                var power = new PowerId(named!);
                return (in HookArgs args) => SimEngine.OpponentsPowerAmount(args.State, args.Owner, power);
            }
            case HookFact.ApplierIsOwner: return (in HookArgs args) => args.Applier == args.Owner ? 1m : 0m;
            case HookFact.LoopRound: return (in HookArgs args) => args.Round;
            case HookFact.PowerIs: return (in HookArgs args) => args.Power.Name == named ? 1m : 0m;
            case HookFact.PowerIsThis:
            {
                var own = Name;
                return (in HookArgs args) => args.Power.Name == own && args.Target == args.Owner ? 1m : 0m;
            }
            case HookFact.EventIsThisCard:
            {
                // A card's own hook (decision #500): the card drawn is of its class (the drawn profile's: SimDrawCard.Listens, read where a card of a listening
                // class is), drawn by its owner, whose piles hold it. One listener per class answers for every copy, as each copy's own test holds for one.
                // An arrow knocked loose (decision #529: Epic Retrieval's source == this): the card whose hit, shot or play knocked it loose, the play in
                // progress the engine raises the hook in (SimEngine.DrainPending), a card of its class played by its owner. The arrow's owner is its own
                // test (power.Applier: EventIsOwners).
                var own = Name;
                // An enchantment's own card (decision #725: Slither's card == base.Card): the card drawn is enchanted by its class (the drawn profile's
                // SimDrawCard.Enchantment), drawn by its owner. One listener per class answers for every enchanted copy, as a card class's does.
                if (Spec.Kind == ModelKind.Enchantment)
                    return (in HookArgs args) =>
                    {
                        if (args.Player != args.Owner) return 0m;
                        if (args.Event != CardEvent.Drawn)
                        {
                            args.State.Unmodelled ??= $"{own}'s hook asks whether a card event's card is its own, which the simulator follows only for a draw";
                            return 0m;
                        }
                        return args.State.DrawnCard?.Enchantment == own ? 1m : 0m;
                    };
                return (in HookArgs args) =>
                {
                    if (args.Event == CardEvent.ArrowDislodged) return args.Play is { } play && play.Owner == args.Owner && play.Card.Name == own ? 1m : 0m;
                    // A cost pass (decision #540: Cho Limbs' and Coda's own cost): the card costed is of its class and its owner's (SimCostedCard; a drawn
                    // profile's carries the class it listens as). A card whose class only a roll or a pick knows is unknown.
                    if (args.Costed is { } costed)
                    {
                        if (costed.Card is { RandomClass: true }) args.State.Unmodelled ??= $"{own} tests whether a card made at random it's asked the cost of is its own";
                        if (costed.Card is { Picked: true }) args.State.Unmodelled ??= PickedClassUnread;
                        return costed.Owner == args.Owner && costed.Card.Name == own ? 1m : 0m;
                    }
                    if (args.Player != args.Owner) return 0m;
                    if (args.Event != CardEvent.Drawn)
                    {
                        args.State.Unmodelled ??= $"{own}'s own hook asks whether a card event's card is this one, which the simulator follows only for a draw";
                        return 0m;
                    }
                    return args.State.DrawnCard?.Listens == own ? 1m : 0m;
                };
            }
            case HookFact.SourceIsThisCard:
            {
                // The card a damage or block comes from is this card (decision #537: Wah Hammer's cardSource == this): of its class, its card play its owner's.
                // One listener per class answers for each copy, as each copy's own test holds for one. A card whose class only a roll or a pick knows is unknown.
                var own = Name;
                return (in HookArgs args) =>
                {
                    var (card, play) = args.Damage is { } damage ? (damage.Card, damage.Play) : args.Block is { } block ? (block.Card, block.Play) : (null, null);
                    if (card is { RandomClass: true }) args.State.Unmodelled ??= $"{own} tests whether a damage's card made at random is its own";
                    if (card is { Picked: true }) args.State.Unmodelled ??= PickedClassUnread;
                    return card?.Name == own && play?.Owner == args.Owner ? 1m : 0m;
                };
            }
            // A card's own copy in its owner's hand (decision #503): the run is one copy's of the cards acting in that hand as the turn ends (RunHandCopies,
            // RunInHand: HookArgs.Copy, its place there from 1); a run for no copy (0) is for the ones elsewhere. A run for each copy wherever it is (decision #549:
            // RunPileCopies) asks that copy's pile.
            case HookFact.CopyInHand:
            {
                var own = Name;
                return (in HookArgs args) => args.PileCopy is { } listed ? CopyIn(args.State, own, listed.Copy, SimCopyPile.Hand) : HandCopy(in args) != null ? 1m : 0m;
            }
            // A card's own copy in a pile (decision #549): the copy a run for each copy wherever it is is for (RunPileCopies: HookArgs.PileCopy).
            case HookFact.CopyPile:
            {
                var own = Name;
                var pile = EnumNames.Parse<SimCopyPile>(named ?? "");
                return (in HookArgs args) =>
                {
                    if (args.PileCopy is { } listed) return CopyIn(args.State, own, listed.Copy, pile);
                    args.State.Unmodelled ??= $"{own}'s own hook tests its copy's pile, which the simulator follows only as it runs the hook for each copy";
                    return 0m;
                };
            }
            // A shot had an arrow (AfterArrowShot's arrow != null): the shot in progress took one (SimEngine.RunShoot: SimState.ArrowAwayAt).
            case HookFact.ShotHadArrow: return (in HookArgs args) => args.State.ArrowAwayAt != Who.None ? 1m : 0m;
            case HookFact.OwnPileCount:
            {
                var own = Name;
                return (in HookArgs args) =>
                {
                    var player = args.State.Player(args.Owner);
                    if (HandCopy(in args) == null || player == null)
                    {
                        args.State.Unmodelled ??= $"{own}'s own hook counts the cards in a pile other than its owner's hand, which the simulator doesn't follow by card";
                        return 0m;
                    }
                    return Math.Max(0, SimEngine.ReadsHandSize(args.State, player).HandCount);
                };
            }
            case HookFact.PowerIn:
            {
                var names = (named ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries).ToHashSet(StringComparer.Ordinal);
                return (in HookArgs args) => names.Contains(args.Power.Name) ? 1m : 0m;
            }
            case HookFact.PowerAmount: return (in HookArgs args) => args.PowerAmount;
            case HookFact.PowerIsDebuff: return (in HookArgs args) => args.Debuff ? 1m : 0m;
            case HookFact.PowerDebuffAtAmount: return (in HookArgs args) => SimModels.IsDebuffAt(args.Power, args.PowerAmount) ? 1m : 0m;
            case HookFact.PowerVisible: return (in HookArgs args) => SimModels.IsVisible(args.State, args.Power, args.Applier, args.PowerTarget) ? 1m : 0m;
            case HookFact.StarsSpent: return (in HookArgs args) => args.Event == CardEvent.StarsSpent ? args.Play?.Card.Stars ?? 0 : 0;
            case HookFact.PowerOnEnemy: return (in HookArgs args) => Who.IsEnemy(args.Target) ? 1m : 0m;
            case HookFact.DealerIsOwner: return (in HookArgs args) => (args.Damage?.Dealer ?? args.Hit?.Dealer) == args.Owner ? 1m : 0m;
            // The attack's attacker is its owner's Osty (decision #530: Flatten's command.Attacker == base.Owner.Osty), the attack in progress's dealer.
            case HookFact.AttackerIsOwnersOsty: return (in HookArgs args) => Who.IsPlayer(args.Owner) && args.Attack is { } attack && attack.Dealer == Who.OstyOf(args.Owner) ? 1m : 0m;
            case HookFact.DealerIsOwnersPet: return (in HookArgs args) => Who.IsPlayer(args.Owner) && Who.PetOwnerOf(args.Damage?.Dealer ?? args.Hit?.Dealer ?? Who.None) == args.Owner ? 1m : 0m;
            case HookFact.TargetIsOwner: return (in HookArgs args) =>
                (args.Damage?.Target ?? args.Block?.Target ?? args.Hit?.Target ?? (args.Hook is HookName.AfterBlockBroken or HookName.TryModifyPowerAmountReceived ? args.Target
                    // The card play's target (ModifyCardPlayCount's target: Tag Team's).
                    : args.Hook == HookName.ModifyCardPlayCount ? args.Play?.Target : null)) == args.Owner ? 1m : 0m;
            case HookFact.PoweredAttack: return (in HookArgs args) => (args.Damage?.Props ?? args.Hit?.Props ?? args.Attack?.Props)?.IsPoweredAttack() == true ? 1m : 0m;
            case HookFact.PoweredBlock: return (in HookArgs args) => args.Block?.Props.IsPoweredBlock() == true ? 1m : 0m;
            case HookFact.CardOrMonsterMove: return (in HookArgs args) => (args.Damage?.Props ?? args.Block?.Props ?? args.Hit?.Props)?.IsCardOrMonsterMove() == true ? 1m : 0m;
            // A damage hook's hit has its card too (AfterDamageReceived's cardSource: Rupture's and Curl Up's test of it).
            case HookFact.FromCard: return (in HookArgs args) => (args.Damage?.Card ?? args.Block?.Card ?? args.Hit?.Card) != null ? 1m : 0m;
            // The damage's card where it is (decision #231): being played is having a card play (a card acting in your hand has none).
            case HookFact.SourceInPlay: return (in HookArgs args) => (args.Damage?.Card ?? args.Block?.Card) != null && (args.Damage?.Play ?? args.Block?.Play) != null ? 1m : 0m;
            case HookFact.SourcePlayIndex: return (in HookArgs args) => (args.Damage?.Play ?? args.Block?.Play)?.PlayIndex ?? 0;
            case HookFact.FromPlay: return (in HookArgs args) => (args.Damage?.Play ?? args.Block?.Play) != null ? 1m : 0m;
            case HookFact.SourceCardVar:
            {
                var key = named ?? throw new InvalidOperationException($"{Name}: a card value with no key");
                return (in HookArgs args) => (args.Damage?.Card ?? args.Block?.Card)?.Vars.TryGetValue(key, out var cardValue) == true ? cardValue : 0m;
            }
            // Its own value where the event's card is this one (decision #529): that copy's, an arrow knocked loose's the play in progress's card (the
            // reader maps it only there: HookReader.EventCardValues). A card that doesn't carry it leaves the simulation unknown, never a silent 0.
            case HookFact.EventCardVar:
            {
                var key = named ?? throw new InvalidOperationException($"{Name}: a card value with no key");
                var own = Name;
                return (in HookArgs args) =>
                {
                    if (args.Event == CardEvent.ArrowDislodged && args.Play?.Card.Vars.TryGetValue(key, out var cardValue) == true) return cardValue;
                    args.State.Unmodelled ??= $"{own}'s own {key} as the card it acts for has it, which the simulator doesn't carry there";
                    return 0m;
                };
            }
            case HookFact.CardIsOwners: return (in HookArgs args) => (args.Damage?.Play ?? args.Block?.Play)?.Owner == args.Owner ? 1m : 0m;
            // The side whose turn ends is the players' as your turn ends (a living player takes part), the enemies' as theirs does (a living enemy:
            // CombatManager.EndEnemyTurnInternal's CreaturesOnCurrentSide); the side whose turn starts, its creatures (CombatManager.StartTurn's
            // CreaturesOnCurrentSide: the living enemies, or the living players and their pets: SimState.TakesPartInTheTurn).
            case HookFact.TakesPart: return (in HookArgs args) => args.State.TakesPartInTheTurn(args.Owner) ? 1m : 0m;
            case HookFact.TakeBound: return (in HookArgs args) => Take(in args) ? 1m : 0m;
            case HookFact.BoundTaken: return (in HookArgs args) => args.Taken?[0] ?? 0;
            case HookFact.BoundCount: return (in HookArgs args) => BoundCount(in args);
            case HookFact.HitUnblocked: return (in HookArgs args) => args.Hit?.Unblocked ?? 0;
            case HookFact.HitBlocked: return (in HookArgs args) => args.Hit?.Blocked ?? 0;
            // The damage's card is the card in play, bound (what its BeforeCardPlayed added for the play, still there).
            case HookFact.SourceBound: return (in HookArgs args) => (args.Hit?.Card ?? args.Damage?.Card) is { } source && args.State.CurrentPlay is { } inPlay && source == inPlay.Card
                && args.State.Bound.Has(BoundKey(in args)) ? 1m : 0m;
            case HookFact.HookCardThere: return (in HookArgs args) => args.Play != null ? 1m : 0m;
            case HookFact.CreatureAlive:
            {
                var creature = CreatureNamed(fact);
                return (in HookArgs args) => CreatureOf(in args, creature) switch
                {
                    var pet when Who.IsPet(pet) => SimEngine.PetHp(args.State, pet) > 0 ? 1m : 0m,
                    var player when Who.IsPlayer(player) => args.State.Player(player) is { Hp: > 0, Died: false } ? 1m : 0m,
                    var id => args.State.Enemy(id) is { } enemy && LivesAsAsked(args.State, args.Owner, enemy) ? 1m : 0m,
                };
            }
            case HookFact.CreatureHp:
            {
                var creature = CreatureNamed(fact);
                return (in HookArgs args) =>
                {
                    var id = CreatureOf(in args, creature);
                    if (Who.IsPet(id)) return Math.Max(0, SimEngine.PetHp(args.State, id));
                    // An enemy's HP that may be one of a range is asked at both its ends (AtEitherHp: decisions #855, #923): the least it may hold, then the most.
                    if (!Who.IsPlayer(id)) return args.State.Enemy(id) is { Alive: true } enemy ? args.State.HpAsAsked(enemy) : 0m;
                    var player = args.State.Player(id);
                    if (player == null || player.Died) return 0m;
                    if (player.Hp == int.MaxValue) args.State.Unmodelled ??= $"{Name} asks a player's HP, which isn't known";
                    return Math.Max(0, player.Hp);
                };
            }
            case HookFact.CreatureBlock:
            {
                var creature = CreatureNamed(fact);
                return (in HookArgs args) =>
                {
                    var id = CreatureOf(in args, creature);
                    // A pet's block isn't followed by the simulator.
                    if (Who.IsPet(id)) { args.State.Unmodelled ??= $"{Name} asks a pet's block, which isn't followed"; return 0m; }
                    if (Who.IsPlayer(id)) return args.State.Player(id) is { Died: false } alive ? alive.Block : 0m;
                    return args.State.Enemy(id) is { } enemy && LivesAsAsked(args.State, args.Owner, enemy) ? enemy.Block : 0m;
                };
            }
            case HookFact.HitTotal: return (in HookArgs args) => args.Hit?.Total ?? 0;
            // The change of an enemy's HP that's a roll (decision #593: a hatch's, a kill's, a number set over it) is a roll's too, the kill's included.
            case HookFact.HpChange: return (in HookArgs args) =>
            {
                var rolled = args.State.Enemy(args.Target);
                if (rolled is not { HpRolled: true }) return args.HpChange;
                args.State.Unmodelled ??= $"the HP of {rolled.Name} is a roll, and {Name} is told how much it changed";
                return 0m;
            };
            case HookFact.TurnPhase: return (in HookArgs args) => (int)SimEngine.TurnPhaseOf(args.State, args.Player);
            case HookFact.CreatureMaxHp:
            {
                var creature = CreatureNamed(fact);
                return (in HookArgs args) =>
                {
                    var id = CreatureOf(in args, creature);
                    if (Who.IsPlayer(id))
                    {
                        if (args.State.Player(id) is { MaxHp: not int.MaxValue } player) return player.MaxHp;
                        args.State.Unmodelled ??= $"{Name} asks a player's max HP, which isn't known";
                        return 0m;
                    }
                    if (Who.IsEnemy(id) && args.State.Enemy(id) is { MaxHp: { } maxHp } enemy) return SimEngine.HpRollRead(args.State, enemy, $"{Name} asks its max HP") ? 0m : maxHp;
                    args.State.Unmodelled ??= $"{Name} asks a creature's max HP, which isn't known";
                    return 0m;
                };
            }
            case HookFact.PlayCountSoFar: return (in HookArgs args) => args.PlayCount;
            case HookFact.XSoFar: return (in HookArgs args) => args.XSoFar;
            case HookFact.PowerCardSource: return (in HookArgs args) => args.State.PowerCardSource;
            case HookFact.ResultLocationSoFar: return (in HookArgs args) => (int)args.Location;
            case HookFact.OwnerBlock: return (in HookArgs args) => args.State.Player(args.Owner)?.Block ?? args.State.Enemy(args.Owner)?.Block ?? 0;
            case HookFact.OwnerHandCount: return (in HookArgs args) => args.State.Player(args.Owner) is { } player ? SimEngine.ReadsHandSize(args.State, player).HandCount : 0;
            case HookFact.OwnerEnergy: return (in HookArgs args) => args.State.Player(args.Owner)?.Energy ?? 0;
            case HookFact.OwnerPotionCount: return (in HookArgs args) => args.State.Player(args.Owner)?.Potions ?? 0;
            case HookFact.OwnerOrbCount when named == null:
                return (in HookArgs args) => args.State.Player(args.Owner)?.Orbs.Count ?? 0;
            case HookFact.OwnerOrbCount:
            {
                var kind = EnumNames.Parse<OrbKind>(named!);
                return (in HookArgs args) =>
                {
                    var count = 0;
                    if (args.State.Player(args.Owner) is { } player) foreach (var orb in player.Orbs) if (orb.Kind == kind) count++;
                    return count;
                };
            }
            case HookFact.DeadIsApplier: return (in HookArgs args) => ApplierOf(in args) is var applier && applier != Who.None && applier == args.Target ? 1m : 0m;
            case HookFact.DeadIsOwner: return (in HookArgs args) => args.Target == args.Owner ? 1m : 0m;
            case HookFact.RemovalPrevented: return (in HookArgs args) => args.RemovalPrevented ? 1m : 0m;
            case HookFact.HasApplier: return (in HookArgs args) => ApplierOf(in args) != Who.None ? 1m : 0m;
            case HookFact.ApplierIsPlayer: return (in HookArgs args) => Who.IsPlayer(ApplierOf(in args)) ? 1m : 0m;
            case HookFact.PlayIsAppliers: return (in HookArgs args) => args.Play is { } play && ApplierOf(in args) is var applier && applier != Who.None && play.Owner == applier ? 1m : 0m;
            case HookFact.TurnNumber: return (in HookArgs args) => args.State.TurnNumberOf(args.Owner) + (args.NextTurn ? 1 : 0);
            // The next turn (a payout there) is the next round's.
            case HookFact.RoundNumber: return (in HookArgs args) => args.State.RoundNumber + (args.NextTurn ? 1 : 0);
            case HookFact.OwnerDead: return (in HookArgs args) => (Who.IsPet(args.Owner) ? SimEngine.PetHp(args.State, args.Owner) <= 0
                : args.State.Player(args.Owner) is { } player ? player.Died || player.Hp <= 0 : args.State.Enemy(args.Owner) is not { Alive: true }) ? 1m : 0m;
            case HookFact.CreatureThere:
            {
                var creature = CreatureNamed(fact);
                return (in HookArgs args) => CreatureOf(in args, creature) != Who.None ? 1m : 0m;
            }
            case HookFact.CreatureIsPlayer:
            {
                var creature = CreatureNamed(fact);
                return (in HookArgs args) => Who.IsPlayer(CreatureOf(in args, creature)) ? 1m : 0m;
            }
            case HookFact.CreatureIsMonster:
            {
                // An enemy, or a pet (Osty is a monster that fights for its player: Creature.IsMonster).
                var creature = CreatureNamed(fact);
                return (in HookArgs args) => CreatureOf(in args, creature) is var id && (Who.IsEnemy(id) || Who.IsPet(id)) ? 1m : 0m;
            }
            case HookFact.CreatureHasPower:
            {
                var creature = CreatureNamed(fact);
                var power = new PowerId(named!);
                return (in HookArgs args) => CreatureOf(in args, creature) is var id && id != Who.None && SimEngine.HasPower(args.State, id, power) ? 1m : 0m;
            }
            // A list of another power's own data on a creature holds a creature (decision #451), as PowerListStep keeps it.
            case HookFact.ListHolds:
            {
                var holder = CreatureNamed(fact);
                var member = fact.Other ?? throw new InvalidOperationException($"{Name}: a list's test with no creature to find");
                var dot = named!.IndexOf('.', StringComparison.Ordinal);
                var (holderPower, listName) = (named[..dot], named[(dot + 1)..]);
                return (in HookArgs args) => CreatureOf(in args, holder) is var id && id != Who.None
                    && SimEngine.FieldsOf(args.State, id)[SimKeys.PerCreature(holderPower, listName, CreatureOf(in args, member))] > 0 ? 1m : 0m;
            }
            // The count of such a list (decision #454: Intercept's IsCovering), as PowerListStep keeps it.
            case HookFact.ListCount:
            {
                var holder = CreatureNamed(fact);
                var countKey = named! + ".Count";
                return (in HookArgs args) => CreatureOf(in args, holder) is var id && id != Who.None ? SimEngine.FieldsOf(args.State, id)[countKey] : 0m;
            }
            // A copy of this power on its owner with this run's applier (decision #454: Covered's AfterRemoved), its copies as they stand.
            case HookFact.CopyWithApplier:
            {
                var creature = CreatureNamed(fact);
                return (in HookArgs args) => CreatureOf(in args, creature) is var id && id != Who.None && HasCopyAppliedBy(args.State, id, ApplierOf(in args)) ? 1m : 0m;
            }
            case HookFact.CreatureHasRelic:
            {
                var creature = CreatureNamed(fact);
                var relic = new RelicId(named!);
                return (in HookArgs args) => CreatureOf(in args, creature) is var id && Who.IsPlayer(id) && SimEngine.RelicsOf(args.State, id).Has(relic) ? 1m : 0m;
            }
            case HookFact.CreaturePowerAmount:
            {
                var creature = CreatureNamed(fact);
                var power = new PowerId(named!);
                return (in HookArgs args) => CreatureOf(in args, creature) is var id && id != Who.None ? SimEngine.PowerOn(args.State, id, power) : 0m;
            }
            case HookFact.SameCreature:
            {
                var (creature, other) = (CreatureNamed(fact), fact.Other ?? throw new InvalidOperationException($"{Name}: {fact.Fact} names one creature"));
                return (in HookArgs args) => CreatureOf(in args, creature) is var id && id != Who.None && id == CreatureOf(in args, other) ? 1m : 0m;
            }
            case HookFact.SameSide:
            {
                var (creature, other) = (CreatureNamed(fact), fact.Other ?? throw new InvalidOperationException($"{Name}: {fact.Fact} names one creature"));
                return (in HookArgs args) => CreatureOf(in args, creature) is var id && CreatureOf(in args, other) is var otherId && id != Who.None && otherId != Who.None
                    && Who.IsEnemy(id) == Who.IsEnemy(otherId) ? 1m : 0m;
            }
            case HookFact.CreatureOnPlayersSide:
            {
                var creature = CreatureNamed(fact);
                return (in HookArgs args) => CreatureOf(in args, creature) is var id && id != Who.None && !Who.IsEnemy(id) ? 1m : 0m;
            }
            case HookFact.CreatureOnEndingSide:
            {
                var creature = CreatureNamed(fact);
                return (in HookArgs args) => CreatureOf(in args, creature) is var id && id != Who.None && Who.IsEnemy(id) == args.State.EnemiesSideNow ? 1m : 0m;
            }
            default: throw new InvalidOperationException($"{Name}: no fact {fact.Fact}");
        }
    }

    private HookCreature CreatureNamed(HookFactValue fact) => fact.Creature ?? throw new InvalidOperationException($"{Name}: {fact.Fact} names no creature");

    /// <summary>
    /// The creature a hook's code names, as the simulator has it (Who.None: none, a null in the game's code): the owner, the damage's dealer
    /// and target (a Modify hook's, a block's, a hit's), the creature that died or a power landed on, the applier it keeps; a pet's player for
    /// its PetOwner (a pet's: its player), none for anyone else's.
    /// </summary>
    private int CreatureOf(in HookArgs args, HookCreature creature)
    {
        var id = creature.Who switch
        {
            HookWho.Owner => args.Owner,
            HookWho.Dealer => args.Damage is { } damage ? damage.Dealer ?? Who.None : args.Hit?.Dealer ?? Who.None,
            // A damage's or block's target; AfterBlockBroken's (no damage of its own: its creature the hook's Target).
            HookWho.Target => args.Damage?.Target ?? args.Block?.Target ?? args.Hit?.Target ?? (args.Hook == HookName.AfterBlockBroken ? args.Target : Who.None),
            HookWho.Breaker => args.Breaker,
            HookWho.Dead or HookWho.PowerOwner or HookWho.RedirectSoFar or HookWho.Asked => args.Target,
            HookWho.Applier => ApplierOf(in args),
            HookWho.Creator => args.Player,
            HookWho.Each => args.Each,
            HookWho.Outer => args.Outer,
            HookWho.Attacker => args.Attack?.Dealer ?? Who.None,
            HookWho.AttackCardOwner => args.Attack?.Card != null ? args.Play?.Owner ?? Who.None : Who.None,
            HookWho.AttackSingleTarget => args.Attack?.SingleTarget ?? Who.None,
            HookWho.PlayOwner => args.Play?.Owner ?? Who.None,
            // A hit's card's player (decision #477: AfterDamageReceived's source.Owner): the card play under way's, as its card is the one played (an attack's
            // card's player, AttackCardOwner, is read the same way).
            HookWho.SourceCardOwner => (args.Damage?.Play ?? args.Block?.Play)?.Owner ?? (args.Hit?.Card != null ? args.Play?.Owner : null) ?? Who.None,
            HookWho.PlayTarget => args.Play?.Target ?? Who.None,
            HookWho.PotionTarget => args.Hook is HookName.BeforePotionUsed or HookName.AfterPotionUsed ? args.Target : Who.None,
            HookWho.FirstListed when creature.Listed is { } listed => ItemsOf(in args, listed) is { Count: > 0 } items ? items[0] : Who.None,
            _ => Who.None,
        };
        return creature.PetOwner ? Who.PetOwnerOf(id) : id;
    }

    /// <summary>
    /// Who applied this power: its Data (DataCreature), as a read power that asks keeps it (ModelSpec.UsesApplier); in its AfterRemoved, the Data the
    /// instance that came off had (decision #454: SimEngine.TellRemoved); Who.None when no one.
    /// </summary>
    private int ApplierOf(in HookArgs args) =>
        args.Hook == HookName.AfterRemoved ? args.Applier
            : DataCreature.In(args.Copy > 0 ? CopyOf(args.State, args.Owner, args.Copy).Data : SimEngine.PowersOf(args.State, args.Owner).DataOf(ThisPower));

    /// <summary>A copy of this power on <paramref name="owner"/> (its one instance where none are listed) was applied by <paramref name="applier"/>.</summary>
    private bool HasCopyAppliedBy(SimState state, int owner, int applier) => applier != Who.None && CopiesAppliedBy(state, owner, applier).Count > 0;

    /// <summary>
    /// The copies of this power on <paramref name="owner"/> that <paramref name="applier"/> applied, in the order they landed (its one instance as copy 1
    /// where none are listed): decision #454.
    /// </summary>
    public List<int> CopiesAppliedBy(SimState state, int owner, int applier)
    {
        var copies = new List<int>();
        var fields = SimEngine.FieldsOf(state, owner);
        var listed = ListedCopies(fields);
        if (listed.Count == 0)
        {
            var powers = SimEngine.PowersOf(state, owner);
            if (powers.Has(ThisPower) && DataCreature.In(powers.DataOf(ThisPower)) == applier) copies.Add(1);
            return copies;
        }
        listed.Sort();
        foreach (var copy in listed)
            if (DataCreature.In(fields.DataOf(CopyKey(copy))) == applier) copies.Add(copy);
        return copies;
    }

    /// <summary>A copy of this power off <paramref name="owner"/> (PowerCmd.Remove of that instance: its AfterRemoved told), decision #454.</summary>
    public void RemoveCopy(SimState state, int owner, int copy) => ChangeCopy(state, owner, copy, delta: null);

    /// <summary>Who applied a copy of it on <paramref name="owner"/> (its one instance's applier where none are listed), Who.None for no one.</summary>
    public int CopyApplier(SimState state, int owner, int copy) => DataCreature.In(CopyOf(state, owner, copy).Data);

    /// <summary>A copy of its own field on <paramref name="owner"/> set (its one instance's where none are listed: listed first, so it can change on its own).</summary>
    public void SetCopyField(SimState state, int owner, int copy, string field, int value)
    {
        ListCopies(state, owner);
        SimEngine.SetField(state, owner, CopyFieldKey(copy, field), value);
    }

    /// <summary>
    /// Every copy of it on <paramref name="owner"/> taken at once (Creature.RemoveAllPowersAfterDeath: every instance off before any AfterRemoved),
    /// each one's amount and Data in the order they landed (the power's own entry where none is listed); their fields go, its entry is the caller's.
    /// </summary>
    public List<(int Amount, int Data)> TakeCopies(SimState state, int owner)
    {
        var copies = new List<(int Amount, int Data)>();
        var fields = SimEngine.FieldsOf(state, owner);
        var listed = ListedCopies(fields);
        if (listed.Count == 0)
        {
            var powers = SimEngine.PowersOf(state, owner);
            if (powers.Has(ThisPower)) copies.Add((powers[ThisPower], powers.DataOf(ThisPower)));
            return copies;
        }
        listed.Sort();
        foreach (var copy in listed)
        {
            copies.Add((fields[CopyKey(copy)], fields.DataOf(CopyKey(copy))));
            fields = WithoutCopy(fields, copy);
        }
        SimEngine.SetFields(state, owner, fields);
        return copies;
    }

    /// <summary>A card event's hook (the card drawn, exhausted, discarded, made...: SimState.EventCard, a draw's its profile).</summary>
    private static bool IsCardEventHook(HookName hook) => hook is HookName.AfterCardDrawn or HookName.AfterCardDrawnEarly or HookName.AfterCardExhausted or HookName.AfterCardDiscarded
        or HookName.AfterCardGeneratedForCombat or HookName.AfterShuffle or HookName.AfterStarsSpent or HookName.AfterStarsGained or HookName.AfterEnergySpent
        or HookName.AfterArrowDislodged;

    /// <summary>Hook.AfterCardDrawn's passes (AfterCardDrawnEarly, AfterCardDrawn): its card the one drawn, its profile (SimState.DrawnCard).</summary>
    private static bool IsDrawHook(HookName hook) => hook is HookName.AfterCardDrawn or HookName.AfterCardDrawnEarly;

    /// <summary>Why a draw hook's test of the drawn card's tag is unknown: a draw whose card isn't read (a teammate's, no draw pile followed).</summary>
    internal const string DrawnTagUnread = "a draw hook tests the tag of a card drawn whose draw isn't read";

    /// <summary>A card's cost pass (SimEngine.HandCost, HandStarCost) or its keyword pass (SimEngine.KeywordAdded): its card the one asked (HookArgs.Costed).</summary>
    private static bool IsCostHook(HookName hook) => hook is HookName.TryModifyEnergyCostInCombat or HookName.TryModifyEnergyCostInCombatLate or HookName.TryModifyStarCost
        or HookName.TryModifyKeywordsInCombat;

    /// <summary>A hook whose card is the card played (its play's or its count's), not an event's.</summary>
    private static bool IsPlayHook(HookName hook) =>
        hook is HookName.BeforeCardPlayed or HookName.AfterCardPlayed or HookName.AfterCardPlayedLate or HookName.ModifyCardPlayCount or HookName.AfterModifyingCardPlayCount
            or HookName.ModifyCardPlayResultLocation or HookName.AfterModifyingCardPlayResultLocation or HookName.ModifyXValue;

    /// <summary>
    /// The type of the hook's card: the card played, or the event's card (a made card's, as the code that made it names it; one drawn as its
    /// profile says). A made card no code names (a roll) has none here: it isn't the card played.
    /// </summary>
    private static SimCardType CardTypeOf(in HookArgs args)
    {
        if (IsCostHook(args.Hook)) return args.Costed?.Card.Type ?? SimCardType.None;
        if (args.Hook is HookName.BeforeAttack or HookName.AfterAttack) return args.Attack?.Card?.Type ?? SimCardType.None;
        if (IsPlayHook(args.Hook)) return args.Play?.Card.Type ?? SimCardType.None;
        return args.Event switch
        {
            CardEvent.Drawn => args.State.DrawnCard is { Status: true } ? SimCardType.Status : args.State.DrawnCard?.Type ?? args.State.EventCard?.Type ?? SimCardType.None,
            CardEvent.Generated => UnreadMadeCard(in args) ? MadeType(args.State) : args.State.EventCard?.Type ?? SimCardType.None,
            // A card exhausted or discarded the event doesn't name (decision #445): never the card played's (True Grit's random exhaust isn't True Grit).
            CardEvent.Exhausted or CardEvent.Discarded when args.State.EventCard == null => TakenTypeNotRead(args.State),
            _ => args.State.EventCard is { Picked: true, Type: SimCardType.None } ? PickedTypeNotRead(args.State) : args.State.EventCard?.Type ?? args.Play?.Card.Type ?? SimCardType.None,
        };
    }

    /// <summary>
    /// Whether the hook's card is a card made whose class isn't read (decision #685): a created-card hook's card (Hook.AfterCardGeneratedForCombat) that
    /// the code that made it doesn't name, a roll's, a pick's or a copy's of a card your pick took (SimState.EventCard null, its pool, where read,
    /// SimState.EventPool), or a read model's roll known by its type alone (SimCard.RandomClass: Calamity's Attacks).
    /// </summary>
    private static bool UnreadMadeCard(in HookArgs args) =>
        args.Event == CardEvent.Generated && !IsCostHook(args.Hook) && !IsPlayHook(args.Hook) && args.Hook is not (HookName.BeforeAttack or HookName.AfterAttack)
        && args.State.EventCard is null or { RandomClass: true };

    /// <summary>
    /// A roll's pool for the hook's owner (decision #694): their character's where the simulation knows it (SimPlayer.Character), every owner's where it
    /// doesn't (an enemy's, a test's, an older report's); null where the pool isn't read.
    /// </summary>
    private static SimCardPool? OwnersPool(SimPoolSource? pool, in HookArgs args) => pool?.For(args.State.Player(args.Owner)?.Character);

    /// <summary>
    /// What a card made whose class isn't read answers to <paramref name="question"/> (decision #685): what every card of its pool answers, as the ledger
    /// asks it (SimCardPool.Passes); where they differ, or no pool is read, unknown (<paramref name="why"/>), and no as before. A read model's roll with no
    /// pool read answers a type question by its type.
    /// </summary>
    private static decimal MadeCardPasses(SimState state, HistoryQuery question, string why)
    {
        if (state.EventPool?.Passes(question) is { } settled) return settled ? 1m : 0m;
        if (state.EventPool == null && state.EventCard is { RandomClass: true } rolled && rolled.Type != SimCardType.None && question.Card == null && question.CardType != SimCardType.None)
            return rolled.Type == question.CardType ? 1m : 0m;
        state.Unmodelled ??= why;
        return 0m;
    }

    /// <summary>The type of a card made whose class isn't read: the one every card of its pool has (a read model's roll: its type), else unknown.</summary>
    private static SimCardType MadeType(SimState state)
    {
        if (state.EventPool is { Cards: [var first, ..] } pool && pool.Cards.All(card => card.Type == first.Type)) return first.Type;
        if (state.EventPool == null && state.EventCard is { RandomClass: true, Type: not SimCardType.None } rolled) return rolled.Type;
        state.Unmodelled ??= MadeTypeUnread;
        return SimCardType.None;
    }

    /// <summary>A question of a card made by its class (card is Sadness), as the ledger asks a pool (decision #685).</summary>
    private static HistoryQuery ClassQuestion(string cardClass) => new(HistoryKind.CardGenerated, HistoryScope.ThisFight, HistoryWhose.Owner) { Card = new CardId(cardClass) };

    /// <summary>A question of a card made by its type (card.Type == CardType.Status), as the ledger asks a pool (decision #685).</summary>
    private static HistoryQuery TypeQuestion(SimCardType type) => new(HistoryKind.CardGenerated, HistoryScope.ThisFight, HistoryWhose.Owner) { CardType = type };

    /// <summary>A card exhausted or discarded whose card isn't known (decision #445): a listener testing its type is unknown.</summary>
    private static SimCardType TakenTypeNotRead(SimState state)
    {
        state.Unmodelled ??= TakenTypeUnread;
        return SimCardType.None;
    }

    /// <summary>A card your pick took whose profile doesn't carry its type (decision #444): a listener testing it is unknown, never the card played's type.</summary>
    private static SimCardType PickedTypeNotRead(SimState state)
    {
        state.Unmodelled ??= PickedTypeUnread;
        return SimCardType.None;
    }

    internal const string PickedTypeUnread = "a listener tests the type of a card known by what the simulation follows of it, and its type isn't read";
    internal const string TakenTypeUnread = "a listener tests the type of a card exhausted or discarded, and which card it is isn't known";
    internal const string PickedClassUnread = "a listener tests which card you picked, and only what the simulation follows of it is known";
    internal const string MadeTypeUnread = "a listener tests the type of a card made at random, and the cards it can be differ in type or aren't read";
    internal const string PickedEtherealUnread = "a listener tests whether a card you picked is Ethereal, and that isn't read";
    internal const string CopiedEtherealUnread = "a copy of a card known only by its type joins your hand, and whether it's Ethereal isn't read";
    internal const string AmountOnTurnStartUnread = "a power's amount as its turn started, read outside the players' next turn's start";
}
