using System.Text.Json.Serialization;

namespace SpireQoL.Sim;

/// <summary>
/// One step of a card's script (docs/SIMULATOR.md "Card scripts"). The engine runs a script's actions in order on every
/// branch; an action may run hooks and branch. Actions are immutable values shared by every branch.
/// </summary>
public abstract record SimAction;

/// <summary>
/// A card play (CardModel.OnPlayWrapper): its body runs once per play (PlayCount, from the game's ModifyCardPlayCount), with
/// BeforeCardPlayed before each play and AfterCardPlayed after it (docs/SIMULATOR.md "The game model").
/// </summary>
/// <param name="Play">The play (its PlayIndex is set for each play).</param>
/// <param name="Body">The card's own actions (OnPlay), then its enchantment's and affliction's.</param>
public sealed record CardPlayAction(SimCardPlay Play, IReadOnlyList<SimAction> Body) : SimAction
{
    /// <summary>The card is played from its owner's hand (it has left it, though HandCount drops only at CardResolved).</summary>
    public bool FromHand { get; init; }
    /// <summary>The card in its owner's hand it is (SimPlay.HandCard; 0: none).</summary>
    public int HandCard { get; init; }
    /// <summary>
    /// Its play count is decided by the simulator's models as it starts (Hook.ModifyCardPlayCount: Echo Form on the fight's log), from
    /// Play.PlayCount as the count the sources it doesn't model gave. False: Play.PlayCount is the whole count.
    /// </summary>
    public bool CountByModels { get; init; }
    /// <summary>
    /// The card upgraded, for its plays after one upgrades it (CardCmd.Upgrade of the card in play, SimEngine.UpgradeCardInPlay): each later play
    /// is this card's, with this body, as OnPlayWrapper's next OnPlay reads the upgraded card. Null: none read (a later play is then unknown).
    /// </summary>
    public CardVersion? Upgraded { get; init; }
    /// <summary>
    /// A card auto-played from one of its owner's piles (SimEngine.PlayFromPile): where its play leaves it (SimState.PlayResultLocation) is kept past
    /// the card play, for the pile move that follows it (the discard pile, the exhaust pile, the top of the draw pile, or the hand it's in already).
    /// </summary>
    public bool FromPile { get; init; }
    /// <summary>
    /// It exhausts once played whatever it is (CardModel.ExhaustOnNextPlay, set by AutoPlayFromDrawPile's forceExhaust: Havoc's), its own result location
    /// (GetResultLocationForCardPlay) before the listeners change it; its exhaust then is the card that played it's doing (indirect).
    /// </summary>
    public bool ExhaustOnNextPlay { get; init; }
    /// <summary>
    /// What its own exhaust does (a card that exhausts itself: its exhaust, then its own reaction to it), run where the play sends it to the exhaust pile;
    /// null for a card that doesn't.
    /// </summary>
    public IReadOnlyList<SimAction>? OwnExhaust { get; init; }
    /// <summary>
    /// Where its own code sends it once played, from each of the base's locations (decision #412: SimPlay.OwnResult: Mourning Blow's hand where it
    /// would be discarded); null: as the base's. A base location missing from it makes the play unknown (OwnResultUnknown).
    /// </summary>
    public IReadOnlyDictionary<SimResultLocation, SimResultLocation>? OwnResult { get; init; }
    public string? OwnResultUnknown { get; init; }
    /// <summary>The card as it lands in its owner's draw or discard pile once played (SimPlay.PileProfile), for a play from your hand; null: not read.</summary>
    public SimDrawCard? PileProfile { get; init; }
    /// <summary>The card as it lands in its owner's exhaust pile once played (SimPlay.ExhaustProfile), where that pile's cards are followed; null: not read.</summary>
    public SimDrawCard? ExhaustProfile { get; init; }
}

/// <summary>A card as a change during its play leaves it (its upgraded copy): the card its later plays' hooks see, and what each of them does.</summary>
public sealed record CardVersion(SimCard Card, IReadOnlyList<SimAction> Body);

/// <summary>
/// A potion drunk or thrown (PotionModel.OnUseWrapper, decision #313): its class, whose it is, and its target (an enemy's id, a player: you or a
/// teammate it's thrown at; Who.None for none).
/// </summary>
/// <param name="Fairy">It's one of the potions <see cref="SimPlayer.Fairies"/> counts: using it leaves one fewer to hold back a death.</param>
public sealed record SimPotionUse(string Name, int Owner, int Target, bool Fairy = false);

/// <summary>
/// A potion's use (PotionModel.OnUseWrapper, decision #313): it leaves its owner's belt (RemoveBeforeUse), BeforePotionUsed, its OnUse (the
/// body, read from its code: SimAdapter.Potion), the game's log of it (History.PotionUsed), then AfterPotionUsed. No card is played: nothing
/// a card play counts or reacts to runs.
/// </summary>
public sealed record PotionUseAction(SimPotionUse Use, IReadOnlyList<SimAction> Body) : SimAction;

/// <summary>
/// The damage of one attack, worked out at each hit from the state (docs/SIMULATOR.md "Pipelines"): the card's base value
/// (per target when it's calculated on the target), its props, and the captured terms of sources the simulator doesn't model,
/// per target. Fixed: the numbers are final (no modelled terms are added).
/// </summary>
public sealed record DamageSpec(decimal Base, SimProps Props)
{
    public IReadOnlyDictionary<int, decimal>? BaseOn { get; init; }
    public IReadOnlyDictionary<int, CapturedTerms>? Captured { get; init; }
    public bool Fixed { get; init; }
    /// <summary>What the base gains with each play of the card before this one (decision #160: Rampage's Increase, Momentum).</summary>
    public decimal GrowsEachPlay { get; init; }
    /// <summary>The enchantment's captured terms are on the first play only: it turns itself off after a play (decision #160: Vigorous).</summary>
    public bool EnchantFirstPlayOnly { get; init; }

    /// <summary>
    /// The base follows a count of the fight's log as the simulation goes (a calculated value: Murder's cards drawn, Gold Axe's plays): the
    /// base was worked out on the board, at that count; each more adds Per (decision #191).
    /// </summary>
    public LoggedAmount? Logged { get; init; }

    /// <summary>
    /// The base is a calculated value whose multiplier is a count the simulator keeps (decision #662: Body Slam's block, Bully's and Time's Up's
    /// power on the target, Mind Blast's and Ashen Strike's piles): Base (its CalculationBase) plus Per times the count as each hit lands
    /// (AttackCommand's CalculatedDamageVar.Calculate at the hit). Where the count can't be told then, the board's number (BaseOn).
    /// </summary>
    public SimMultiplier? Multiplied { get; init; }

    public decimal BaseFor(int target) => BaseOn != null && BaseOn.TryGetValue(target, out var baseOnTarget) ? baseOnTarget : Base;
    public CapturedTerms TermsFor(int target) => Captured != null && Captured.TryGetValue(target, out var terms) ? terms : CapturedTerms.None;
}

/// <summary>
/// A calculated value's multiplier that is a count the simulator keeps, read from its code (decision #662), and what each one adds (the value's
/// extra, CalculatedVar.GetExtraVar: a damage's ExtraDamage, a block's CalculationExtra, decision #664): the play owner's block (Body Slam), the
/// hit's target's amount of a power (Bully, Time's Up: 0 where the attack has no single target, as Calculate(null) gives), the cards in the play
/// owner's draw or exhaust pile (Mind Blast, Ashen Strike), their Osty's HP or max HP while he lives (Unleash, Protector: decision #664;
/// Sacrifice's, times 3: kept where its code stores it, KeepAmountAction, decision #663). Count's comparison isn't used: only what it counts
/// (SimEngine.CountOf).
/// </summary>
public sealed record SimMultiplier(CountCondition Count, decimal Per)
{
    /// <summary>Each this many counted is one, rounded down (No Escape: Math.Floor(the target's Doom / DoomThreshold), decision #939); null: each one is.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public int? Every { get; init; }

    /// <summary>What a count of <paramref name="counted"/> adds to the value's base.</summary>
    public decimal Of(int counted) => Per * (Every is { } every and > 0 ? counted / every : counted);
}

/// <summary>
/// An amount a calculated value gives (CalculatedVar: base + extra × its multiplier), its multiplier a count of the fight's log (decision
/// #191): the amount on the board was worked out at <paramref name="AtStart"/>; each one the ledger counts more adds <paramref name="Per"/>
/// (the extra value times what each entry adds to the multiplier).
/// </summary>
public sealed record LoggedAmount(HistoryQuery Query, decimal Per, int AtStart)
{
    /// <summary>The multiplier asks whether <see cref="Query"/> has any entry (Any: 1 when it has, 0 when not), not its count.</summary>
    public bool Any { get; init; }

    /// <summary>
    /// The multiplier's other questions, each added to <see cref="Query"/>'s (decision #671: v0.114.0's MelodyCmd.MelodiesThisTurn, whether a Wah, a
    /// Cho and a Ki card were played this turn, one each); null: Query's alone. <see cref="AtStart"/> is then their sum on the board.
    /// </summary>
    public IReadOnlyList<LoggedTerm>? Also { get; init; }

    /// <summary>
    /// What the multiplier takes away while its own card is being played (decision #674: Helix Drill's energy spent this turn, less its own play's), asked
    /// as that play runs (the play in progress, SimState.CurrentPlay, is its card's own): None where it takes nothing away. On the board no play of it is
    /// under way, so <see cref="AtStart"/> takes nothing away.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public OwnPlayEnergy LessOwnPlay { get; init; }

    /// <summary>
    /// What the ledger counted since the board, for the play's owner; 0 (the board's amount) where a question has no count: the start state has no seed for
    /// it, or an event of the prediction it may count wasn't read. That falls back without a <c>?</c> (the owner's call), and is noted for the audits to
    /// count (SimState.BoardCountUsed, decision #675).
    /// </summary>
    public decimal More(SimState state, int owner)
    {
        if (Value(state, owner) is { } now) return Per * (now - OwnPlay(state) - AtStart);
        state.BoardCountUsed ??= WhyUnknown(state, owner);
        return 0m;
    }

    /// <summary>Why a question of the multiplier has no count (its first that hasn't), for the audits' count of the board's numbers used.</summary>
    private string WhyUnknown(SimState state, int owner)
    {
        var query = LoggedTerm.Of(state, owner, Query, Any) == null ? Query : Also?.FirstOrDefault(term => LoggedTerm.Of(state, owner, term.Query, term.Any) == null)?.Query ?? Query;
        return SimEngine.HistoryUnknownWhy(state, owner, query);
    }

    /// <summary>What <see cref="LessOwnPlay"/> takes away for the play in progress: the energy it spent (none for an auto-play), or its card's cost.</summary>
    private int OwnPlay(SimState state) => (LessOwnPlay, state.CurrentPlay) switch
    {
        (OwnPlayEnergy.Spent, { AutoPlay: false } play) => play.Card.Energy,
        (OwnPlayEnergy.Cost, { } play) => play.Card.Energy,
        _ => 0,
    };

    /// <summary>The multiplier now, for the play's owner: each question's count (or, asked with Any, 1 when it has any), summed; null where one has no count.</summary>
    private int? Value(SimState state, int owner)
    {
        var value = LoggedTerm.Of(state, owner, Query, Any);
        if (value == null) return null;
        if (Also == null) return value;
        foreach (var term in Also)
        {
            var part = LoggedTerm.Of(state, owner, term.Query, term.Any);
            if (part == null) return null;
            value += part;
        }
        return value;
    }
}

/// <summary>
/// What a logged multiplier takes away while its own card is being played (LoggedAmount.LessOwnPlay, decision #674), as its code says it: nothing; the
/// energy the play in progress spent (beta's Helix Drill: its own CardPlay, the last of its plays started this turn with none finished, its
/// Resources.EnergySpent, none for an auto-play: CardCmd.AutoPlay spends nothing); or its card's cost while it's in the play pile (main's Helix Drill:
/// card.Pile.Type == Play, card.EnergyCost.GetWithModifiers(All), an auto-play's too).
/// </summary>
public enum OwnPlayEnergy { None, Spent, Cost }

/// <summary>One more question of a logged multiplier (<see cref="LoggedAmount.Also"/>): its count, or, asked with Any, 1 when it has any entry.</summary>
public sealed record LoggedTerm(HistoryQuery Query, bool Any)
{
    /// <summary>A question's part of the multiplier for the player: its count, or 1 or 0 asked with Any; null where it has no count.</summary>
    internal static int? Of(SimState state, int owner, HistoryQuery query, bool any) =>
        SimEngine.HistoryCount(state, owner, query) is { } count ? any ? (count > 0 ? 1 : 0) : count : null;
}

/// <summary>
/// An attack (AttackCommand): BeforeAttack, its hits (each through BeforeDamageReceived, the damage pipeline, block and HP
/// loss, AfterDamageGiven and AfterDamageReceived), then AfterAttack. Dealer: you unless the play is Osty's. Its hits without the attack's hooks
/// where no attack command is around them (<see cref="Command"/>).
/// </summary>
public sealed record AttackAction(int Hits, SimPlay.Target Mode, DamageSpec Damage) : SimAction
{
    /// <summary>Where its hit count comes from (decision #189): Hits, or what the simulator reads as it runs (Fiend Fire: the cards taken).</summary>
    public SimCount HitsFrom { get; init; }
    /// <summary>Its hits follow a count of the fight's log as the simulation goes (Finisher's Attacks this turn: decision #191).</summary>
    public LoggedAmount? HitsLogged { get; init; }
    /// <summary>
    /// Its hits are a calculated hit count whose multiplier the play kept where its code works it out (KeepAmountAction under this name: Barrage's
    /// orbs, worked out as its OnPlay builds the attack, decision #669): HitsBase (its CalculationBase) plus the kept part, through the game's hit-count
    /// hooks (HitsWithHooks). Null: Hits.
    /// </summary>
    public string? HitsKept { get; init; }
    /// <summary>The calculated hit count's CalculationBase (HitsKept).</summary>
    public int HitsBase { get; init; }
    /// <summary>
    /// The game's hit-count hooks (Hook.ModifyAttackHitCount: Thumbscrew's one more past one) on each hit count from 0, taken from the game on the board
    /// (its hooks can't change in a turn): a kept hit count's hits (HitsKept) or the cards a take took (HitsFrom: Fiend Fire); one past the list adds the last one's change.
    /// </summary>
    public IReadOnlyList<int>? HitsWithHooks { get; init; }
    /// <summary>The enemy aimed at (Mode Single; -1: the play's target).</summary>
    [JsonConverter(typeof(CreatureIdJson))]
    public int TargetId { get; init; } = Who.None;
    /// <summary>Osty makes the attack (his hits: Thorns hits him; your Envenom and The Boot don't apply).</summary>
    public bool ByOsty { get; init; }
    /// <summary>Rain Shot: after a hit on the target, every other hittable enemy takes that hit's damage (overkill included).</summary>
    public bool Splash { get; init; }
    /// <summary>
    /// Echoing Slash: the hit on every enemy (Mode All) runs once more for each enemy a round killed (attackCount +=
    /// WasTargetKilled), until a round kills none.
    /// </summary>
    public bool RepeatPerKill { get; init; }
    /// <summary>A shot's attack: it only happens when the shot had an arrow (ArrowCmd.ShootArrowAtTarget runs the attack inside ImpaleTarget).</summary>
    public bool NeedsArrow { get; init; }
    /// <summary>
    /// Blossom Shot: once the attack is over, its player gains Stretch equal to the damage its hits dealt (the sum of each result's
    /// TotalDamage + OverkillDamage: blocked, unblocked and overkill), none when it didn't happen (a shot with no arrow).
    /// </summary>
    public bool StretchFromDamage { get; init; }
    /// <summary>The attack command its hits are part of: its own (the default), an attack context's, or none.</summary>
    public SimAttackCommand Command { get; init; }
}

/// <summary>
/// The attack command an attack's hits are part of, which decides what BeforeAttack and AfterAttack are told of (decisions #765, #768). Only
/// AttackCommand.Execute and an attack context (AttackContext.CreateAsync, and its disposal) run Hook.BeforeAttack and Hook.AfterAttack, on both
/// branches; CreatureCmd.Damage runs neither.
/// </summary>
public enum SimAttackCommand
{
    /// <summary>Its own attack (DamageCmd.Attack ... Execute): aimed at its target alone where its Targeting set one, with its damage's props.</summary>
    Own,
    /// <summary>
    /// CreatureCmd.Damage calls inside an attack context (AttackCommand.CreateContextAsync, their results given to AttackContext.AddHit: Echoing
    /// Slash, Omnislice, Rain Shot, Timber): the attack its BeforeAttack and AfterAttack are told of is the context's, built aimed at every opponent
    /// with ValueProp.Move (no single target, and none of its damage's own props), whatever its hits are aimed at.
    /// </summary>
    Context,
    /// <summary>
    /// An attack card's CreatureCmd.Damage with no attack context around it: no BeforeAttack and no AfterAttack, no attack logged (the
    /// CreatureAttackedEntry is AttackCommand's), its dealer not attacking (Creature.IsAttacking); what its damage dealt and killed is still the
    /// play's (a block from the damage dealt, WasTargetKilled).
    /// </summary>
    None,
    /// <summary>
    /// CreatureCmd.Damage calls inside an attack context the play's other damages share (Timber's hit, then its hit on everyone once it killed, decision
    /// #890): the attack is the context's (BeginAttackContextAction to EndAttackContextAction), one BeforeAttack and one AfterAttack around them all,
    /// each damage the attack's next hit.
    /// </summary>
    SharedContext,
}

/// <summary>
/// An attack context several of a play's damages share, made (AttackContext.CreateAsync: Hook.BeforeAttack told of the context's attack): what one
/// damage's Context does before its hits (decision #890).
/// </summary>
public sealed record BeginAttackContextAction : SimAction;

/// <summary>
/// That context's end (AttackContext.DisposeAsync, where the code's await using goes out of scope: Hook.AfterAttack told of the same attack, once,
/// after every damage given to it, whichever of them happened).
/// </summary>
public sealed record EndAttackContextAction : SimAction;

/// <summary>
/// Double Energy (PlayerCmd.GainEnergy(Energy)): its player gains as much energy as they have when it resolves, the cost already
/// spent (decision #117).
/// </summary>
public sealed record GainEnergyAsHeldAction : SimAction;

/// <summary>
/// A draw the card acts on, by what it drew (decision #118: CardPileCmd.Draw's result), run with its reaction in one step so the
/// branches of what was drawn stay apart until it's settled: Escape Plan's block when it draws a Skill, Pillage drawing again while
/// it draws an Attack (and your hand has room), Scrape discarding what it drew unless it costs 0. Each draw is a branch per profile
/// of your draw pile (decision #90), which carries the type or the cost while such a card is in your hand.
/// </summary>
public sealed record DrawnCardAction(int Count) : SimAction
{
    public bool Indirect { get; init; } = true;
    /// <summary>Escape Plan: <see cref="Block"/> when the card it drew is of this type.</summary>
    public SimCardType BlockIf { get; init; }
    public GainBlockAction? Block { get; init; }
    /// <summary>Pillage: draws again while the card it drew is of this type and your hand has room.</summary>
    public SimCardType DrawAgainIf { get; init; }
    /// <summary>Scrape: discards the cards it drew unless they cost 0.</summary>
    public bool DiscardUnlessFree { get; init; }
}

/// <summary>
/// What a block gain's amount adds to its Base as it runs (CreatureCmd.GainBlock's amount, read from the card's code: decision #194): nothing,
/// what the play's last attack dealt (Fisticuffs: its results' TotalDamage + OverkillDamage), the gainer's own block (Entrench), or the play's
/// target's block times PerBlock (Mimic's calculated block on its target), the card's owner's block times PerBlock (Demonic Shield's, given to a
/// teammate: decision #655), a power's amount summed over the living enemies times PerBlock (Mirage's Poison: decision #661), the amount the
/// play kept where its code stores it (KeepAmountAction: Sacrifice's, worked out before Osty's kill and gained after it, decision #663), or a
/// calculated block's multiplier that is a count the simulator keeps, asked as the gain runs (Multiplied: Stack's discard pile, decision #733).
/// </summary>
public enum SimBlockBase { Given, AttackDealt, OwnBlock, TargetBlock, OwnerBlock, EnemiesPower, Kept, Counted }

/// <summary>
/// A calculated value the card's code works out into a local before a command that changes what it counts, and uses after it (Sacrifice: decimal
/// blockGain = CalculatedBlock.Calculate(...) before CreatureCmd.Kill of Osty, then CreatureCmd.GainBlock(blockGain): decision #663): its
/// multiplier's count times Per worked out here, where the code stores it, and kept for the play (SimState.PlayTests under Value) for the step that
/// uses it (SimBlockBase.Kept). Where the count can't be told, the board's (AtBoard: what the read gave over the value's CalculationBase).
/// </summary>
public sealed record KeepAmountAction(string Value, SimMultiplier Multiplied, decimal AtBoard) : SimAction;

/// <summary>Block (CreatureCmd.GainBlock) through the block pipeline, Times times; to you or the play's targeted teammate.</summary>
public sealed record GainBlockAction(int Times, decimal Base, SimProps Props) : SimAction
{
    /// <summary>Where its number of gains comes from (decision #189): Times, or what the simulator reads as it runs.</summary>
    public SimCount TimesFrom { get; init; }
    /// <summary>What its amount adds to Base as it runs (SimBlockBase).</summary>
    public SimBlockBase BaseFrom { get; init; }
    /// <summary>For SimBlockBase.TargetBlock: the block per block the target has (a calculated value's multiplier: its CalculationExtra).</summary>
    public decimal PerBlock { get; init; }
    /// <summary>For SimBlockBase.EnemiesPower: the power whose amount on each living enemy is summed (Mirage's Poison).</summary>
    public PowerId? SummedPower { get; init; }
    /// <summary>For SimBlockBase.Kept: the calculated value whose kept amount it adds (KeepAmountAction.Value: Sacrifice's CalculatedBlock).</summary>
    public string? KeptValue { get; init; }
    /// <summary>
    /// For SimBlockBase.Counted: the count its calculated block multiplies and what each one adds (its CalculationExtra), asked as the gain runs
    /// (decision #733: Stack's discard pile); where the count can't be told then, <see cref="CountedAtBoard"/>.
    /// </summary>
    public SimMultiplier? Multiplied { get; init; }
    /// <summary>For SimBlockBase.Counted: what the board's read gave over Base (its CalculationBase), for a count that can't be told as the gain runs.</summary>
    public decimal CountedAtBoard { get; init; }
    public CapturedTerms? Captured { get; init; }
    /// <summary>Fixed: the amount is final (no modelled terms).</summary>
    public bool Fixed { get; init; }
    /// <summary>Who gains it: you (Who.You), or a teammate (Who.Teammate(k)).</summary>
    public int To { get; init; } = Who.You;
    /// <summary>What the base gains with each play of the card before this one (decision #160: Goopy's +1).</summary>
    public decimal GrowsEachPlay { get; init; }
    /// <summary>The enchantment's captured terms are on the first play only: it turns itself off after a play (decision #160).</summary>
    public bool EnchantFirstPlayOnly { get; init; }
    /// <summary>
    /// The block it came to is kept for a later step of the play that reads it (CreatureCmd.GainBlock's result: Toric Toughness's SetBlock, decision #567),
    /// in the play's own tests (SimKeys.BlockGained): 0 where nothing lands (the fight ending, its gainer out of it).
    /// </summary>
    public bool KeepsAmount { get; init; }
}

/// <summary>
/// A block worked out through the block pipeline on the play's owner and not gained (Hook.ModifyBlock with the card as its source: Glitterstream's
/// BlockNextTurn, decision #567): its base, its props, and the terms captured for sources that can't change during the turn.
/// </summary>
public sealed record SimBlockAmount(decimal Base, SimProps Props, CapturedTerms? Captured);

/// <summary>Applies a power (PowerCmd.Apply): to the play's target, every enemy, or one creature. Artifact takes a debuff.</summary>
public sealed record ApplyPowerAction(PowerId Power, int Amount) : SimAction
{
    public enum Where { Target, AllEnemies, You, Creature, RandomEnemy }
    public Where To { get; init; } = Where.Target;
    public int Creature { get; init; }
    /// <summary>
    /// The power lands as a debuff for an amount of 0 or more (its class's PowerModel.Type), whoever it lands on; what its listeners are told is
    /// the type at the amount given (PowerModel.GetTypeForAmount: SimEngine.LandsAsDebuff, decision #495).
    /// </summary>
    public bool Debuff { get; init; }

    /// <summary>
    /// The temporary power (a TemporaryStrengthPower or TemporaryDexterityPower class: Piercing Wail's, Flex Potion's) this application lands as
    /// the stat of (Power: Strength, Dexterity): kept on the creature by the stat that landed, so its own turn's end gives it back (decision #496:
    /// SimEngine.KeepTemporary). Null for any other.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public PowerId? Temporary { get; init; }
    /// <summary>
    /// The amount adds this for what the power's target holds of the counted power as it lands (No Escape's CalculatedDoom, decision #939), so a replay
    /// counts what the first play gave; Amount is then the value's CalculationBase. Null: Amount alone.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public SimMultiplier? Multiplied { get; init; }
    /// <summary>The amount is what the applier has of that power when it lands (Cho Ki: PowerCmd.Apply of your Stretch amount).</summary>
    public bool CopiesOwn { get; init; }
    /// <summary>The amount is what the play's target has of that power when it lands (Molten Fist: PowerCmd.Apply of its Vulnerable amount).</summary>
    public bool CopiesTarget { get; init; }
    /// <summary>The amount is what the play's target has of this other power when it lands (Dominate: your Strength, its Vulnerable).</summary>
    public PowerId? TargetsAmountOf { get; init; }
    /// <summary>
    /// The amount is what the play's last attack dealt, block included (Blight Strike: PowerCmd.Apply&lt;DoomPower&gt; of the sum of its results'
    /// TotalDamage), as it lands.
    /// </summary>
    public bool FromAttackDealt { get; init; }
    /// <summary>
    /// The amount is the block the play's last kept block gain came to (Dodge and Roll: PowerCmd.Apply&lt;BlockNextTurnPower&gt; of its
    /// CreatureCmd.GainBlock's result, decision #567: GainBlockAction.KeepsAmount), 0 where nothing landed.
    /// </summary>
    public bool FromBlockGained { get; init; }
    /// <summary>The amount is the applier's block as it lands (Prolong: PowerCmd.Apply&lt;BlockNextTurnPower&gt; of its creature's Block, decision #567).</summary>
    public bool FromOwnBlock { get; init; }
    /// <summary>
    /// The amount is this block through the block pipeline as it lands, without gaining it (Glitterstream: PowerCmd.Apply&lt;BlockNextTurnPower&gt;
    /// of Hook.ModifyBlock of its BlockNextTurn value with the card as its source, decision #567). Null: not a block amount.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public SimBlockAmount? BlockOf { get; init; }
    /// <summary>Applications (RandomEnemy: each to a random hittable enemy, a branch per target: Bouncing Flask).</summary>
    public int Times { get; init; } = 1;
    /// <summary>
    /// The new copy is aimed at this player once it lands (decision #322: Imitation Learning's PlayerTarget = cardPlay.Target.Player after its
    /// PowerCmd.Apply): its amount kept under that player (SimEngine.AimNewCopy). Null: not aimed.
    /// </summary>
    public AimedPlayer? AimedAt { get; init; }
    /// <summary>
    /// Who applies it, when it isn't the play's player (decision #335): the player a potion is thrown at applying it to themselves (Duplicator,
    /// Focus Potion: PowerCmd.Apply's applier the target). Null: the play's player.
    /// </summary>
    public int? Applier { get; init; }
}

/// <summary>
/// PowerCmd.ModifyAmount of the holder's copy of <paramref name="Power"/> aimed at a player (decision #322: Imitation Learning's power already
/// aimed at its target, Frantic Escape's enemy Sandpit aimed at you), by <paramref name="Amount"/>: SimEngine.ModifyAimedCopy. Nothing without
/// such a copy (the code's own test of it guards the step).
/// </summary>
public sealed record ModifyAimedPowerAction(PowerId Power, AimHolder Holder, AimedPlayer Aim, int Amount) : SimAction
{
    /// <summary>FirstEnemyWithPower: the power that enemy has.</summary>
    public PowerId? HolderPower { get; init; }
    /// <summary>Its applier is the holder (Frantic Escape's sandpitEnemy); else the play's owner.</summary>
    public bool AppliedByHolder { get; init; }
}

/// <summary>
/// An enemy's move's attack (DamageCmd.Attack, decision #195): its intent's hits from <paramref name="FirstHit"/>, <paramref name="Hits"/> of
/// them (SimEnemy.Intent, or Hits), each through the damage pipeline as it lands, run by the enemy turn at its place in the move.
/// </summary>
public sealed record MoveAttackAction(int FirstHit, int Hits) : SimAction;

/// <summary>
/// A power an enemy's move applies (PowerCmd.Apply, decision #195): on each creature of <paramref name="To"/> (an enemy's id, Who.You,
/// Who.Teammate(k)) that's alive when it runs, its applier the enemy, Artifact taking a debuff.
/// </summary>
public sealed record MovePowerAction(PowerId Power, int Amount, IReadOnlyList<int> To, bool Debuff) : SimAction
{
    /// <summary>
    /// The temporary Strength or Dexterity power (ITemporaryPower) this is the stat of, as a card's (ApplyPowerAction.Temporary, decision #496): the
    /// stat lands, and the power itself is kept on its creature by the stat that landed, so its own turn's end gives it back (decision #499). Null for any other.
    /// </summary>
    public PowerId? Temporary { get; init; }

    /// <summary>
    /// The player the new copy is aimed at (decision #603: a power the move makes and aims first, The Insatiable's Sandpit at each player): its landed
    /// amount kept under that player (SimEngine.AimNewCopy). Null: not aimed.
    /// </summary>
    public int? AimedAt { get; init; }
}

/// <summary>
/// A step of an enemy's move the simulator can't build whose power (or added creature, or stun) the projection follows (decision #603: SimAdapter.
/// LeftOutFollowed): reviewed as changing nothing this enemy turn, so a projection knows the turn through its end and nothing after it
/// (SimState.UnmodelledAtTheirTurnEnd, <paramref name="Reason"/>). Nothing outside a projection.
/// </summary>
public sealed record MoveLeftOutAction(string Reason) : SimAction;

/// <summary>
/// An enemy's move setting a number of one of its own powers' state (decision #607): a power's own method the move calls on its GetPower&lt;T&gt;(), read as
/// the move's steps (decision #420), storing to that power's state a read model keeps (Test Subject's Respawn calling Adaptable's DoRevive: isReviving
/// back to false, so its ShouldAllowHitting lets hits through again; Decimillipede's Reattach the same). The field <paramref name="Key"/> among the enemy's
/// fields set to <paramref name="Value"/> while it holds <paramref name="Power"/> (the call is on its own power: none, no call).
/// </summary>
public sealed record MovePowerFieldAction(PowerId Power, string Key, int Value) : SimAction;

/// <summary>
/// Block an enemy's move gives (CreatureCmd.GainBlock, decision #195): on each enemy of <paramref name="To"/> alive when it runs, its amount
/// through the game's block math when the adapter read it.
/// </summary>
public sealed record MoveBlockAction(int Amount, IReadOnlyList<int> To) : SimAction;

/// <summary>
/// An enemy's move setting a property of its own monster that one of its attack intents' damage reads (decision #337: Waterfall Giant's About to
/// Blow storing its Steam Eruption as SteamEruptionDamage, Pressure Gun adding 5 to CurrentPressureGunDamage), kept in its fields under
/// <paramref name="Field"/> (IntentHit.BaseFrom) for the projection's later turns: the amount of its own power <paramref name="OwnPower"/> as the
/// step runs, else <paramref name="Amount"/> more than it was when <paramref name="Adds"/> (<paramref name="Now"/> as the adapter read it, until a
/// move set it), else <paramref name="Amount"/>. <paramref name="Unknown"/>: a value that couldn't be read, so a later hit reading it isn't known.
/// Only a projection runs it (SimState.Forecasting): no later turn's hit is simulated anywhere else.
/// A number its move rules count (decision #411, <paramref name="Counter"/>: Two-Tailed Rat's TurnsUntilSummonable, which each of its moves counts down) is
/// kept the same way, but one not known stays not known, and one written in a way that isn't read (Call for Backup's count, set on every rat) is
/// forgotten on every enemy of its class: what asks it is unknown from there.
/// </summary>
public sealed record MoveStoreAction(string Field, int Amount, bool Adds = false, int Now = 0, PowerId? OwnPower = null, string? Unknown = null, bool Counter = false) : SimAction;

/// <summary>
/// An enemy's move stunning itself (CreatureCmd.Stun of its own creature, decision #271: Bowlbug Rock's Headbutt when it's off balance, under a
/// WhenAction asked of it as the step runs: its own state, SimCounted.MonsterState). Its move this turn is under way, so the
/// stunned move is its next (SimEngine.Stun: it's stunned for the turn after). <paramref name="StunnedAs"/>: the move of its own the stunned move is
/// (decision #647, as #586's SimAdapter.StunnedAs: the one move state of its monster's machine whose code is the one the stun is given, going on to
/// the move it's making, with a stun's intent: Bowlbug Rock's Dizzy), which a projection rolls as its next turn; null: none.
/// </summary>
public sealed record MoveStunAction(string? StunnedAs = null) : SimAction;

/// <summary>
/// A creature an enemy's move adds to the fight (CreatureCmd.Add&lt;T&gt;: Fogmog's Eye with Teeth, The Obscura's Parafright), read from its code
/// as a death's are (SimSpawn: every HP it can start with, the powers its AfterAddedToRoom gives it). It joins as the step runs, after the
/// enemies' turn has listed who acts (CombatManager.ExecuteEnemyTurn's Enemies.ToList()), so it makes no move this turn; it's in the fight for
/// the rest of it (the later moves, the turn's end) and the forecast's later turns. One with an HP among several (Two-Tailed Rat's rat, Ovicopter's
/// eggs) joins with its HP a roll (SimEnemy.HpRolled, decision #593), after a play and in the projection alike.
/// </summary>
public sealed record MoveSpawnAction(SimSpawn Spawn) : SimAction
{
    /// <summary>
    /// The powers the move then applies to the creature it added (PowerCmd.Apply on CreatureCmd.Add's result: Fabricator's Minion on its bot, decision
    /// #379), its applier the summoner, once it has joined.
    /// </summary>
    public PowerSet AfterJoin { get; init; } = PowerSet.Empty;
}

/// <summary>
/// CreatureCmd.Heal of a monster's move (decision #417: Knowledge Demon's Ponder, Waterfall Giant's Siphon): each creature of <paramref name="To"/> heals
/// <paramref name="Amount"/>, up to its max HP (SimEngine.Heal: AfterCurrentHpChanged told after). A projection follows no one's HP.
/// </summary>
public sealed record MoveHealAction(int Amount, IReadOnlyList<int> To) : SimAction
{
    /// <summary>
    /// The amount is what each creature healed lacks of its max HP as the step runs (CreatureCmd.Heal(c, c.MaxHp - c.CurrentHp): Illusion's revive),
    /// not <see cref="Amount"/>: the HP it has then, which a play before it may have changed.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool ToMax { get; init; }
}

/// <summary>
/// CreatureCmd.SetMaxHp (<paramref name="Current"/> false) or SetMaxAndCurrentHp (true) of a monster's move (decision #417: Test Subject's revive, Tough Egg's
/// hatch): each enemy of <paramref name="To"/> gets <paramref name="Amount"/> as its max HP, its HP no more than that; with Current, its HP that too
/// (AfterCurrentHpChanged told the change). At 0 it dies. A projection follows no one's HP.
/// </summary>
public sealed record MoveSetHpAction(int Amount, IReadOnlyList<int> To, bool Current) : SimAction
{
    /// <summary>
    /// Every HP a roll sets, each as likely (decision #592: Tough Egg's hatch, RunRng.Niche.NextInt between its hatchling's least and most HP, the bounds read
    /// from its code, never the roll), Amount the least; null when the amount is read. The creature's HP is a roll from there (SimEnemy.HpRolled, decision
    /// #593): never branched on, what later reads or changes it unknown.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<int>? Rolled { get; init; }
}

/// <summary>
/// CreatureCmd.Kill of a monster's move (decision #417: Gas Bomb and Waterfall Giant after their attack): each creature of <paramref name="To"/> not dead
/// yet dies, its death's hooks as it dies (SimEngine.KillEach). A projection follows no one's death (decision #308).
/// </summary>
public sealed record MoveKillAction(IReadOnlyList<int> To) : SimAction;

/// <summary>
/// CreatureCmd.Escape of a monster's move (decision #417: Fat Gremlin, Thieving Hopper): each enemy of <paramref name="To"/> alive leaves the fight, its
/// powers removed with it, no death hooks (CreatureCmd.Escape: RemoveAllPowersInternalExcept, then CombatState.CreatureEscaped). One with Impaled
/// (its arrows dislodged as it goes) isn't followed. The projection's later turns have it gone.
/// </summary>
public sealed record MoveEscapeAction(IReadOnlyList<int> To) : SimAction;

/// <summary>
/// PowerCmd.Remove of a monster's move (decision #417: Owl Magistrate's Soar, Waterfall Giant's Steam Eruption, Tough Egg's Hatch): <paramref name="Power"/>
/// off each creature of <paramref name="To"/> (SimEngine.RemovePower: its AfterRemoved told), the projection's later turns too.
/// </summary>
public sealed record MoveRemovePowerAction(PowerId Power, IReadOnlyList<int> To) : SimAction;

/// <summary>
/// A move's loop taking off a creature every power a filter of their classes lets through (decision #423: Tough Egg's hatch, foreach over
/// base.Creature.Powers.Where(p =&gt; !(p is MinionPower) &amp;&amp; !(p is ImpaledPower)).ToList(), PowerCmd.Remove(item)): every power of each creature of
/// <paramref name="To"/> but those of <paramref name="Kept"/> (the classes the filter lets through none of), in the order they were applied, as the
/// step runs (SimEngine.RemovePower, each's AfterRemoved), so a power a play put on it goes too; the projection's later turns too.
/// </summary>
public sealed record MoveRemovePowersAction(IReadOnlyList<PowerId> Kept, IReadOnlyList<int> To) : SimAction;

/// <summary>
/// A number of their own a move sets on every enemy of a class (decision #416: Call for Backup's ForEach over the rats, each's CallForBackupCount the most
/// of theirs plus one): each living enemy of <paramref name="Monster"/> gets the most of their <paramref name="Field"/> plus <paramref name="MostPlus"/>.
/// One of them not holding it forgets it on all. Only a projection runs it (SimState.Forecasting), as MoveStoreAction.
/// </summary>
public sealed record MoveCounterOfEachAction(string Monster, string Field, int MostPlus) : SimAction;

/// <summary>
/// A creature an enemy's move adds that it picks at random (decision #379: CreatureCmd.Add of RunRng.MonsterAi.NextItem of a set of monsters,
/// Fabricator's bots): one of <paramref name="Options"/>, each equally likely, other than the one its own field <paramref name="Field"/> holds (the
/// last it made: kept in SimEnemy.Fields as each pick's MonsterCode, read on the board as <paramref name="LastNow"/> until a pick sets it), the pick
/// stored there. Never rolled: the enemy turn starts with a branch per pick (SimEngine.PickSpawns), each its share of the chance, before any
/// move runs (nothing in the turn but the enemy's own picks changes what it can pick).
/// </summary>
public sealed record MovePickSpawnAction(IReadOnlyList<SimSpawn> Options, string? Field, string? LastNow) : SimAction
{
    /// <summary>The powers the move then applies to the creature it added (as MoveSpawnAction's).</summary>
    public PowerSet AfterJoin { get; init; } = PowerSet.Empty;

    /// <summary>A monster's code in an enemy's fields (its class name's FNV-1a hash: the same on every run).</summary>
    public static int MonsterCode(string monster)
    {
        unchecked
        {
            var hash = (int)2166136261;
            foreach (var character in monster) hash = (hash ^ character) * 16777619;
            return hash;
        }
    }
}

/// <summary>
/// A card's stun of the enemy it's played at (CreatureCmd.Stun(cardPlay.Target), decision #299: Whistle): its next move the stunned move
/// (Creature.StunInternal), so it doesn't act this enemy turn; nothing on one that's dead (StunInternal's IsDead test).
/// </summary>
public sealed record StunTargetAction : SimAction;

/// <summary>
/// HP the card costs its owner (CreatureCmd.Damage of its owner with the props every card's HP cost passes, SimEngine.HpCostProps), dealt by them
/// from the card in play, through the one path for damage to a player (SimEngine.DamagePlayer, decision #219).
/// </summary>
public sealed record LoseHpAction(int Amount) : SimAction;

/// <summary>
/// CreatureCmd.LoseMaxHp of the card's owner from its play (Brightest Flame: decision #341): HP above the new max lost first, as the HP its card costs
/// (CreatureCmd.Damage with the card as its source: dealt by its owner, Unblockable, Unpowered, Move), then the max set, at least 1 (SimEngine.LoseMaxHp).
/// </summary>
public sealed record LoseMaxHpAction(int Amount) : SimAction;

/// <summary>
/// A part of the play the adapter couldn't read from the game (Sts2State.ReadScope: a member a game update renamed): what's built
/// from it is a guess, so the play is unknown (SimState.Unmodelled), named by the member.
/// </summary>
public sealed record UnreadAction(string Member) : SimAction;

/// <summary>Something the play does that the simulator doesn't follow (SimState.Unmodelled, decision #92): the play is unknown, with why.</summary>
public sealed record NotModelledAction(string Reason) : SimAction;

/// <summary>
/// The play's target's debuffs as the card's code takes them where it runs (Misery, decision #293: each power on the target whose amount is a
/// debuff, PowerModel.TypeForCurrentAmount, with its amount, before its attack), kept for the rest of the play (SimState.PlayTests) for
/// <see cref="SpreadKeptDebuffsAction"/>.
/// </summary>
public sealed record KeepTargetDebuffsAction : SimAction;

/// <summary>
/// The debuffs <see cref="KeepTargetDebuffsAction"/> kept, onto every hittable enemy but the play's target, enemy by enemy, each in the order the
/// target had them (Misery's loops: PowerCmd.ModifyAmount of the one already there, else PowerCmd.Apply of a clone: both through the amount
/// hooks and Artifact), applied by the play's owner.
/// </summary>
public sealed record SpreadKeptDebuffsAction : SimAction;

/// <summary>
/// Cards of the playing player's leaving their hand mid-play: the ones it discards and exhausts from there (its takes: TakeFromHandAction),
/// right after they go. Count: how many (Whole: every card in the hand now, whatever they were).
/// </summary>
public sealed record LeaveHandAction(int Count) : SimAction
{
    public bool Whole { get; init; }
}

/// <summary>
/// A card you pick from the playing player's discard pile put on top of their draw pile (CardPileCmd.Add to PileType.Draw at CardPilePosition.Top
/// after a CardSelectCmd pick from the discard pile: Wah Ki, Cosmic Indifference), when the discard pile holds one: SimEngine.PickDiscardOntoDrawTop.
/// </summary>
public sealed record PickDiscardOntoDrawTopAction : SimAction;

/// <summary>
/// Where a count a play's action uses comes from (decision #189): a number the adapter gave, or something the simulator reads on its own
/// state when the action runs, so a replay's later play counts the board the earlier ones left.
/// </summary>
public enum SimCount
{
    /// <summary>The number the action gives.</summary>
    Given,
    /// <summary>The cards this play's last take took (TakeFromHandAction: Fiend Fire's hits, Storm of Steel's Shivs, Calculated Gamble's draws).</summary>
    CardsTaken,
    /// <summary>The room in the play owner's hand now (The Moon's Shivs, Crash Landing's statuses, Scrawl's draws).</summary>
    HandRoom,
}

/// <summary>How a TakeFromHandAction takes its cards.</summary>
public enum HandTakeWay
{
    /// <summary>Every card of the collection in the hand now (Fiend Fire your hand, Second Wind its non-Attacks).</summary>
    Each,
    /// <summary>Cards you pick, up to Most (Acrobatics, Burning Pact, Purity): how many is exact, which never is (decision #188).</summary>
    Pick,
    /// <summary>Cards a roll takes, up to Most (True Grit, Thrash).</summary>
    Random,
}

/// <summary>
/// Cards a play takes from its owner's hand (CardCmd.Exhaust, Discard, Transform, CardPileCmd.Add back onto the draw pile), decided on
/// the state as the action runs (decision #189): each play takes what it finds there, so a replay's later play takes what the earlier
/// ones left and what they drew. They leave the hand (unless they're transformed in place), then each sets off <see cref="Event"/> one
/// card at a time, with <see cref="EachCard"/> after each (a loop's other commands: Second Wind's block). How many it took is the play's
/// CardsTaken (SimCount), for what counts them later (Fiend Fire's hits).
/// </summary>
public sealed record TakeFromHandAction(HandTakeWay Way) : SimAction
{
    /// <summary>What each card taken sets off (Exhausted, Discarded, Generated for a transform); null: nothing (put back on the draw pile).</summary>
    public CardEvent? Event { get; init; }
    /// <summary>The card a transform makes of each, when its code names it (Begone's Minion Strike): its created-card event's card. Null: not known.</summary>
    public SimCard? Made { get; init; }
    /// <summary>
    /// A pick its test sends one way or the other (The Hermit: a Curse is exhausted, any other card discarded): Event for a card the
    /// filter lets through, this for one it doesn't. When the hand holds both, which happens is your pick (decision #188): neither is set off.
    /// </summary>
    public CardEvent? EventIfNot { get; init; }
    /// <summary>A pick's or a roll's most cards a play.</summary>
    public int Most { get; init; } = 1;
    /// <summary>
    /// The take's filter (its card and step, SimDrawCard.TakenBy): only the cards in the hand it lets through. Null: any card.
    /// </summary>
    public string? Filter { get; init; }
    /// <summary>
    /// Every pile's cards the filter lets through (its name marked: SimDrawCard.EveryPile; Flak Cannon's statuses), its hand's share gone by the take before
    /// it (decision #889); <see cref="Matching"/> counts them all.
    /// </summary>
    internal bool FromEveryPile => Filter?.StartsWith(SimDrawCard.EveryPile, StringComparison.Ordinal) == true;
    /// <summary>The cards in the hand the filter lets through as the card play starts (the adapter's count; the simulator follows it after).</summary>
    public int Matching { get; init; }
    /// <summary>The cards leave the hand (false: transformed where they are).</summary>
    public bool Leaves { get; init; } = true;
    /// <summary>From the owner's draw pile instead of the hand (Cleanse): the pick is a card of the pile (decision #188).</summary>
    public bool FromDrawPile { get; init; }
    /// <summary>
    /// The cards it takes go on top of the owner's draw pile (CardPileCmd.Add to PileType.Draw at CardPilePosition.Top after a pick from the hand: Glimmer,
    /// Thinking Ahead, Photon Cut), so a draw later in the simulation draws them: the cards in the hand as the play starts by profile, the card played
    /// left out (the board read's: SimEngine.PutOntoDrawTop picks among them; empty when they aren't read). Null: they go nowhere the simulation follows.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public IReadOnlyList<SimDrawGroup>? OntoDrawTop { get; init; }
    /// <summary>
    /// A pick from the hand it discards or exhausts (Acrobatics, Survivor, Burning Pact, True Grit+): the cards in the hand as the play starts by profile, the
    /// card played left out (the board read's), so each way of picking is followed (decision #441: SimEngine.PickFromHand), the card picked leaving what the
    /// hand follows of it and doing what it does as it goes (Drum of Battle's energy, a Sly card's play). On a discard of your whole hand (Calculated Gamble,
    /// Wheel of Fortune), the cards it puts into your discard pile (decision #442). With a <see cref="Filter"/>, your hand's cards the same way, the filter's
    /// test of each its profile's (decision #448: SimDrawCard.TakenByFilter): the cards a loop lets through, the cards a pick could take. Null: not read (a
    /// pick is a card, decision #188).
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public IReadOnlyList<SimDrawGroup>? PickedFrom { get; init; }
    /// <summary>
    /// The type every card it takes has, where its filter is a test of the card's type (Thrash's Attacks, The Hermit's Curses: decision #445), so each card
    /// event tells it; None: not one type.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public SimCardType TakenType { get; init; }
    /// <summary>
    /// A random card it takes whose cards are read (<see cref="PickedFrom"/>): what acts when exhausted among the cards it can take, run before it where those
    /// cards turn out not to be the ones your hand holds (the play's ExhaustFromHandAction, its filter's Only or Except: Thrash's Attacks), the take then as
    /// before decision #445. Null: none where it has a filter, any card where it has none.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public ExhaustFromHandAction? UnfollowedExhaust { get; init; }
    /// <summary>
    /// What acts when exhausted among the cards it exhausts from your hand, where those aren't each followed as the card they are (the play's
    /// ExhaustFromHandAction: Drum of Battle; decision #732): which cards is decided from the hand the take finds, and their energy given once the take's
    /// cards have gone, as CardCmd.Exhaust's AfterCardExhausted runs your powers and relics (Dark Embrace's draw) before a card's own hook. Null: none.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public ExhaustFromHandAction? ActingWhenExhausted { get; init; }
    /// <summary>
    /// You choose how many it takes (a selector whose least and most differ: Ashwater's 0 to any, Purity's up to 3, Gambler's Brew's discard): how many is
    /// your later decision (decision #406), so with a card it could take, what follows from it is unknown.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool ChoosesHowMany { get; init; }
    /// <summary>
    /// From a teammate's hand whose cards aren't known (decision #922): how many of them it finds to take (Thrash's Attack, Second Wind's cards that aren't)
    /// isn't either, none to as many as it takes at the most, each a way (SimEngine.TakeAnyNumber).
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool AnyNumber { get; init; }
    /// <summary>What the play does after each card it takes, before the next (the take's loop's other commands).</summary>
    public IReadOnlyList<SimAction> EachCard { get; init; } = Array.Empty<SimAction>();
    /// <summary>
    /// A take of each card it lets through: the ones among them in the hand as the play starts that act there as the turn ends (decision #402: Compact
    /// turns a Wither into Fuel, and the Wither's damage goes with it). Each leaves the end-of-turn cards the simulation follows in your hand.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public IReadOnlyList<TurnEndCard>? TurnEndTaken { get; init; }
    /// <summary>
    /// A discard of your whole hand with a Sly card in it as the play starts (Calculated Gamble, Storm of Steel: CardModel.IsSlyThisTurn): each Sly card
    /// among the cards it takes, as your hand's cards by profile (<see cref="PickedFrom"/>) have them, plays itself once every card is discarded and
    /// <see cref="ThenDraws"/> are done (CardCmd.DiscardAndDraw's AutoPlay, AutoPlayType.SlyDiscard: decision #579); unknown where those cards aren't
    /// every card it takes.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool SlyInHand { get; init; }
    /// <summary>
    /// The draws of the same CardCmd.DiscardAndDraw (Calculated Gamble's), on a discard of your whole hand that plays its Sly cards (<see cref="SlyInHand"/>):
    /// they run after every card's discard and before the Sly cards' plays, as the game's do. Null: its draws, if any, are actions after it.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public IReadOnlyList<SimAction>? ThenDraws { get; init; }
}

/// <summary>
/// Cards a play moves from your draw pile (Wish, Secret Weapon, Seeker Strike, Anointed...) or your discard pile (FromDiscard:
/// Hologram, Dredge, The World...) into your hand with CardPileCmd.Add, <paramref name="Count"/> of them: each leaves its pile and
/// joins the hand as it is (what acts there at the end of your turn, Ethereal, what Stampede could pick; the hand's count is the
/// play's HandDelta). Eligible: how many cards of each pile profile (SimDrawCard.Key) it can take. Random (Anointed, The World:
/// TakeRandom): each eligible card equally likely, a branch per profile. Otherwise you choose, a later decision: a branch per way of
/// picking (decisions #437, #440: each card the simulation follows, and a plain one where there is one).
/// </summary>
public sealed record TakeToHandAction(int Count, IReadOnlyDictionary<string, int> Eligible) : SimAction
{
    public bool Random { get; init; }
    public bool FromDiscard { get; init; }
    /// <summary>
    /// Each card joins the hand's count as it's taken, into a full hand going to the discard pile instead (CardPileCmd.Add), so what
    /// the play does next finds it there (decision #189). False: the play's HandDelta counts it (the test shorthand).
    /// </summary>
    public bool JoinsHand { get; init; }
    /// <summary>Where its count comes from as it runs (decision #189): Count, or at most Count of your hand's room (The World).</summary>
    public SimCount CountFrom { get; init; }
}

/// <summary>
/// The top <paramref name="Count"/> cards of the play owner's draw pile looked at (Ki Chant's Take(drawPile.Cards, Cards), decision #703), as many as it
/// holds: its known top in order, then the unordered rest, each card a branch by profile weighted by its count (the order is hidden). You pick
/// <see cref="IntoHand"/> of them into your hand (CardSelectCmd.FromCombatPile over the pile, filtered to the ones looked at: a branch per way of picking,
/// decisions #437, #440), each joining as it comes (into a full hand, the discard pile: CardPileCmd.Add); with <see cref="DiscardsRest"/> the others are
/// discarded (CardCmd.Discard of the ones still in the draw pile): into your discard pile as the cards they are, then their AfterCardDiscarded. From the
/// draw pile, not your hand: no Sly card among them plays itself.
/// </summary>
public sealed record LookAtTopAction(int Count) : SimAction
{
    /// <summary>How many of the cards looked at you pick into your hand.</summary>
    public int IntoHand { get; init; }
    /// <summary>The cards looked at but not picked are discarded.</summary>
    public bool DiscardsRest { get; init; }
    /// <summary>With no draw pile read (a teammate's), the cards it looks at on the board: the counts alone then.</summary>
    public int OnBoard { get; init; }
}

/// <summary>
/// Cards auto-played from the top of the play owner's draw pile (CardPileCmd.AutoPlayFromDrawPile with CardPilePosition.Top), one
/// after another: Havoc (one, exhausted after: ForceExhaust), Cascade (X), The Devil (one per card it exhausted; Upgrade: The Devil+
/// upgrades each first).
/// </summary>
public sealed record AutoPlayFromDrawAction(int Count) : SimAction
{
    public bool ForceExhaust { get; init; }
    public bool Upgrade { get; init; }
    /// <summary>Where its count comes from as it runs (decision #189): Count, or the cards the play took (The Devil: one per card it exhausted).</summary>
    public SimCount CountFrom { get; init; }
}

/// <summary>
/// PotionCmd.TryToProcure of a potion for the play's owner (decision #362: Alchemize's random potion, which CreateRandomPotionInCombat never makes a Fairy
/// in a Bottle): into their belt when it has room (Player.AddPotionInternal: SimPlayer.Potions below SimPlayer.PotionSlots), then Hook.AfterPotionProcured
/// (Belt Buckle takes its Dexterity off); nothing with a full belt.
/// </summary>
public sealed record ProcurePotionAction() : SimAction;

/// <summary>
/// PlayerCmd.GainGold for the play's owner, once Hook.ModifyGoldGained left some (decision #362: Hand of Greed's kill; the adapter asks the game's hook on
/// the board): Hook.AfterGoldGained (Dragon Fruit's max HP). The gold itself isn't followed: nothing in a fight reads it.
/// </summary>
public sealed record GainGoldAction() : SimAction;

/// <summary>
/// MelodyCmd.LoseAll of the play's owner (v0.115.0: Steady Cadence's, decision #759): a reset in the fight's log, so every melody they held is lost and the
/// next Wah, Cho or Ki play gains it again (SimKeys.LoseMelodies). No hook is told.
/// </summary>
public sealed record LoseMelodiesAction() : SimAction;

/// <summary>A player's pile a card's auto-play takes the cards it plays from (CardCmd.AutoPlay of cards there).</summary>
public enum SimPile { Hand, Draw, Discard, Exhaust }

/// <summary>How a card's auto-play takes the cards it plays from their pile (AutoPlayCardsAction), read from its code.</summary>
public enum AutoPlayWay
{
    /// <summary>Every card of the list its code makes as it begins, in the pile's order (Cho Chorus' Wah and Ki cards, Eidolon's Ethereal cards, Knife Trap's Shivs).</summary>
    Each,
    /// <summary>One card at random among the pile's cards as they are then, each round (FirstOrDefault(StableShuffle): Uproar's Attack, The Fool's card).</summary>
    Random,
    /// <summary>The list its code makes as it begins, shuffled, its first Count cards (Take(StableShuffle, Cards): Beat Down's Attacks): random cards, none twice, one after another.</summary>
    Shuffled,
}

/// <summary>
/// Cards of the play owner's <paramref name="Pile"/> a card plays (CardCmd.AutoPlay, decision #360): the ones its code's filter lets through (the cards
/// whose profile or hand card lists <paramref name="Key"/>: SimDrawCard.AutoPlayedBy, SimHandCard.AutoPlayedBy), taken the way its code takes them
/// (<paramref name="Way"/>; <paramref name="Count"/> rounds for a random one, the most for a shuffled list), each played free with its own play as the
/// board built it (CardCmd.AutoPlay: at a random hittable enemy for a card aimed at one, or at the play's target when its code gives it), then gone where a
/// card played goes. A pick at random is a branch per card there by its count, never the pile's order; a pick you make is no auto-play of this kind
/// (decision #188 keeps its `?`).
/// </summary>
public sealed record AutoPlayCardsAction(string Key, SimPile Pile, AutoPlayWay Way, int Count) : SimAction
{
    /// <summary>Each card is played at the play's target (Knife Trap's Shivs: cardPlay.Target), not a random one.</summary>
    public bool AtTarget { get; init; }
    /// <summary>Each card is upgraded first (Knife Trap+'s CardCmd.Upgrade of each Shiv before it plays): its upgraded play (SimDrawCard.FromPileUpgraded).</summary>
    public bool Upgraded { get; init; }
    /// <summary>
    /// When no card passes the filter, the key of a second filter its code falls back on (Uproar's any Attack, an Unplayable one too: a card it then finds
    /// goes to the discard pile unplayed, CardCmd.AutoPlay); null for none.
    /// </summary>
    public string? Fallback { get; init; }
}

/// <summary>
/// The play owner's draw pile shuffled with their discard pile (CardPileCmd.Shuffle), after <paramref name="HandIn"/> joined the draw
/// pile (Reboot: every card in your hand, CardPileCmd.Add to the draw pile; the hand itself leaves with LeaveHandAction).
/// </summary>
public sealed record ShuffleDrawPileAction(IReadOnlyList<SimDrawGroup> HandIn) : SimAction
{
    /// <summary>Only when the draw pile holds fewer than this many cards and the discard pile has some (Ki Chant's, ShuffleIfNecessary's); 0: always.</summary>
    public int WhenShorterThan { get; init; }
    /// <summary>
    /// The draw pile's own cards go back on its top in their order once the discard pile is shuffled in beneath (Ki Chant's CardPileCmd.Add of the
    /// draw pile's cards as they were, CardPilePosition.Top, after its Shuffle: decision #703), with <see cref="WhenShorterThan"/>: the play then looks
    /// at more cards than they are, so it takes every one of them (SimDrawPile.ShuffledBeneath).
    /// </summary>
    public bool KeepsDrawOnTop { get; init; }
}

/// <summary>What a play of yours does to a teammate's cards (TheirCardsAction).</summary>
public enum TheirCards
{
    /// <summary>Their whole hand into their draw pile (Bottled Potential).</summary>
    HandIntoDrawPile,
    /// <summary>Their discard pile shuffled into their draw pile.</summary>
    DiscardPileIntoDrawPile,
    /// <summary>Their whole hand exhausted (Glowwater Potion).</summary>
    HandExhausted,
    /// <summary>As many cards of their hand as they choose exhausted (Ashwater).</summary>
    ChosenExhausted,
    /// <summary>As many cards of their hand as they choose discarded, and as many drawn (Gambler's Brew).</summary>
    ChosenDiscardedThenDrawn,
    /// <summary>Cards they pick from their draw pile into their hand (Droplet of Precognition, Tutor).</summary>
    DrawPileIntoHand,
    /// <summary>Cards they pick from their discard pile into their hand (Liquid Memories).</summary>
    DiscardPileIntoHand,
}

/// <summary>
/// A play of yours that acts on the cards of a teammate (<paramref name="Player"/>), whose hand and piles are followed by count (decision #920): the counts
/// everyone sees, and what hears each card, whichever card it is (SimEngine.RunTheirCards). <see cref="Count"/>: how many they pick.
/// </summary>
public sealed record TheirCardsAction(int Player, TheirCards Change) : SimAction
{
    public int Count { get; init; } = 1;
}

/// <summary>How a play picks the cards it exhausts (ExhaustFromHandAction).</summary>
public enum ExhaustPick { Random, All, Chosen }

/// <summary>
/// A play exhausting others (after its Exhausted event): what the ones that act when exhausted do (SimPlayer.ExhaustingInHand:
/// Drum of Battle's energy). Every card in the hand (All), one at random (Random: each card equally likely), or the one you choose
/// (Chosen: your later decision, so unknown while one could be picked). Only and Except filter by type (None: any). A pick from your draw
/// pile (Cleanse) is its take's own (TakeFromHandAction.FromDrawPile: each way of picking).
/// </summary>
public sealed record ExhaustFromHandAction(ExhaustPick Pick) : SimAction
{
    public SimCardType Only { get; init; }
    public SimCardType Except { get; init; }
}

/// <summary>
/// A card that acts when exhausted, sent to the exhaust pile once it's played (its Exhaust, or a model's: Corruption), its own AfterCardExhausted then
/// (Drum of Battle's, decision #534): its energy as many times as its own GeneratePlayCount gives at that moment (SimEngine.ExhaustedEnergy).
/// <paramref name="Player"/>: its owner.
/// </summary>
public sealed record ExhaustedEnergyAction(SimCard Card, int Energy, int Player) : SimAction;

/// <summary>
/// Card events of a play (from what the card does: its program's steps), each card's hooks in turn. Indirect: an exhaust, discard,
/// draw, creation or shuffle the card causes (the Indirect procs setting shows their tabs); the card's own exhaust is direct.
/// </summary>
public sealed record CardEventAction(CardEvent Event, int Count) : SimAction
{
    public bool Indirect { get; init; }
    /// <summary>Only on a card play's first play (stars a card spends: a replay doesn't spend them again).</summary>
    public bool FirstPlayOnly { get; init; }
    /// <summary>
    /// The stars each stars-gained event gives (PlayerCmd.GainStars' amount, the change the game's log has: decision #673); null where it isn't read,
    /// or for any other event. What the ledger sums for a question of the stars gained (Radiate's).
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public int? Amount { get; init; }
    /// <summary>The card the event is about, when known (the played card exhausting itself: Burning Sticks reads its type).</summary>
    public SimCard? Card { get; init; }
    /// <summary>
    /// The pool a made card whose class isn't named (<see cref="Card"/> null: a roll, a pick among rolled cards, a copy of a card your pick took) is
    /// drawn from, as its code reads (decision #682): the ledger's questions every card of it answers the same way are settled. Null: not read.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public SimCardPool? Pool { get; init; }
    /// <summary>
    /// The player it happens to (who draws, who created the card: Who.Teammate(k) for Huddle Up's draws and Blade Symphony's
    /// Shivs); null: the play's owner.
    /// </summary>
    public int? Player { get; init; }
    /// <summary>Where its count comes from (decision #189): Count, or what the simulator reads as it runs (the cards taken, your hand's room).</summary>
    public SimCount CountFrom { get; init; }
    /// <summary>
    /// Its events are cards joining the owner's hand as they happen (cards made into your hand; draws with no draw pile read), into a
    /// full hand none (decision #189). False: the play's HandDelta counts them (the test shorthand).
    /// </summary>
    public bool JoinsHand { get; init; }
    /// <summary>
    /// The card is one you pick from cards offered, and you may skip the pick (CardSelectCmd.FromChooseACardScreen with canSkip: Colorless Potion,
    /// Discovery): whether it joins your hand is your later decision (decision #408). It's counted in the hand (SimPlayer.MaybeSkipped), and what reads
    /// the hand's size or room after it is unknown where taking it or not changes it.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool YouMaySkip { get; init; }
    /// <summary>
    /// The player whose hand the cards join, when it isn't the player the event happens to: a card made by you for a teammate (Largesse's goes
    /// to their hand, its created-card event is yours: Hook.AfterCardGeneratedForCombat's creator). Null: the event's player.
    /// </summary>
    public int? IntoHandOf { get; init; }
    /// <summary>The filtered takes of the play each card it makes would be taken by (decision #189: SimDrawCard.TakenBy); null: not known.</summary>
    public IReadOnlyList<string>? TakenBy { get; init; }
    /// <summary>
    /// The card it makes, by its class's name, when it's one: into a full hand it goes to its owner's discard pile (CardPileCmd.Add), as its
    /// profile (SimPlayer.MadeCards). Null: not known (it isn't followed into the pile).
    /// </summary>
    public string? MadeCard { get; init; }
    /// <summary>
    /// The pile outside the hand the made cards go to (decision #814: CardPileCmd.AddGeneratedCardToCombat into the discard or draw pile, Anger's copy, Overclock's
    /// Burn, Severance's Souls), so a shuffle or a draw later in the same simulation finds them there; null: a hand (<see cref="JoinsHand"/>) or no pile followed.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public SimMadeInto? IntoPile { get; init; }
    /// <summary>The player whose pile <see cref="IntoPile"/> is, when it isn't the event's player (a copy Outrage makes for a teammate); null: the event's player.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public int? IntoPileOf { get; init; }
    /// <summary>
    /// What a made card is in the pile it goes to (<see cref="IntoPile"/>) where the action knows it itself: a copy of the card played, as the board read its
    /// clone (decision #814). Null: its class's profile (<see cref="MadeCard"/>, SimPlayer.MadeCards), or a card of unknown kind there.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public SimDrawCard? PileCard { get; init; }
    /// <summary>
    /// The cards are made through CardPileCmd.AddGeneratedCardsToCombat (AddGeneratedCardToCombat, AddToCombatAndPreview), which logs each one
    /// (CombatHistory.CardGenerated) before CardPileCmd.Add returns once the fight is ending: made as the fight ends, they're in the fight's log and
    /// nowhere else (decision #473). False: a command that returns at its start then (CardCmd.Transform, ForgeCmd.Forge), or not known.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool LoggedAsTheFightEnds { get; init; }
}

/// <summary>
/// Where in a pile outside the hand a card a play makes goes (decision #814: CardEventAction.IntoPile), as the make's pile and position say
/// (CardPileCmd.Add: Bottom appends, Top puts it first, Random at one of the pile's count + 1 spots, each as likely).
/// </summary>
public enum SimMadeInto
{
    /// <summary>The discard pile's bottom (its last card: a followed copy is last in its order).</summary>
    Discard,
    /// <summary>The discard pile, at its top or a random spot: the followed copies' order there is known only while they're all one profile.</summary>
    DiscardAnywhere,
    /// <summary>The draw pile at a random spot: a branch for each spot among the cards known on top, and one for anywhere in the rest.</summary>
    DrawAtRandom,
    /// <summary>The draw pile's top: the next card drawn.</summary>
    DrawTop,
}

/// <summary>
/// Damage from a card that isn't an attack (CreatureCmd.Damage: Capture Spirit) to the play's target, through the damage pipeline
/// with the card as its source. No BeforeAttack or AfterAttack: Curl Up, Flutter and the like don't react.
/// </summary>
public sealed record DamageAction(DamageSpec Damage) : SimAction
{
    /// <summary>The enemy it's dealt to when it isn't the play's target (a potion's: decision #313); null: the play's target.</summary>
    public int? TargetId { get; init; }
    /// <summary>
    /// Every hittable enemy as the command starts, one after another, the deaths after the last (CreatureCmd.Damage of a list: Explosive
    /// Ampoule's HittableEnemies).
    /// </summary>
    public bool EveryEnemy { get; init; }
    /// <summary>
    /// The players it's dealt to first, in the fight's order (CreatureCmd.Damage of every creature but the pets: Foul Potion's, the fight's allies
    /// before its enemies), each still alive as their turn in the list comes, through the one path for damage to a player (decision #219); null: none.
    /// </summary>
    public IReadOnlyList<int>? Players { get; init; }
    /// <summary>What deals it, as Incoming Damage names a player's damage (the potion's or card's class).</summary>
    public string? Source { get; init; }
}

/// <summary>
/// A card calling a power's own command on each hittable enemy's instance of it, one enemy after another (Outbreak: PoisonPower.Trigger on each
/// enemy's poison): the command as the power's code runs it (ModelSpec.Commands, a read model's RunCommand), decision #210.
/// </summary>
public sealed record ModelCommandAction(string Power, string Method) : SimAction;

/// <summary>
/// CreatureCmd.Kill of each hittable enemy whose own <paramref name="Power"/> answers its <paramref name="Question"/> (End of Days: DoomPower.DoomKill of
/// GetDoomedCreatures(HittableEnemies), each one's Doom at least its HP, the question read from the power's code: ModelSpec.Tests), the list worked
/// out as the action starts, then the listeners told it (Hook.AfterDiedToDoom: <see cref="TellsDiedToDoom"/>) unless it's empty.
/// </summary>
public sealed record KillEachAction(PowerId Power, string Question) : SimAction
{
    public bool TellsDiedToDoom { get; init; }
}

/// <summary>An older report's name for Outbreak's ModelCommandAction (PoisonPower.Trigger on each enemy's poison), read as it.</summary>
public sealed record TriggerPoisonAction : SimAction;

/// <summary>
/// Expose: the play's target loses all its block (CreatureCmd.LoseBlock: AfterBlockBroken when it had some, Burrowed). Its Artifact after it is a
/// <see cref="RemoveTargetPowerAction"/> of its own (decision #557); an older report's RemoveArtifact is read as nothing.
/// </summary>
public sealed record StripBlockAction : SimAction;

/// <summary>
/// A power of the play's target taken off it (PowerCmd.Remove&lt;T&gt;(cardPlay.Target): Expose's Artifact after its block, decision #557), its
/// AfterRemoved told (SimEngine.RemovePower). Nothing when there's no living target or it doesn't have it.
/// </summary>
public sealed record RemoveTargetPowerAction(PowerId Power) : SimAction;

/// <summary>
/// A power of the play's owner taken off them (PowerCmd.Remove&lt;T&gt;(Owner.Creature): Rain Shot's Aim and Quietus after its shot), its
/// AfterRemoved told (SimEngine.RemovePower). Nothing when they don't have it.
/// </summary>
public sealed record RemoveOwnPowerAction(PowerId Power) : SimAction;

/// <summary>The play's target dies if it's alive at or below this HP (Judgement: CreatureCmd.SetCurrentHp to 0).</summary>
public sealed record ExecuteAction(int Threshold) : SimAction;

/// <summary>The piles of a player's cards a CardCmd.Upgrade goes over (UpgradeCardsAction): their hand, draw, discard and exhaust piles.</summary>
[Flags]
public enum UpgradedPiles { None = 0, Hand = 1, Draw = 2, Discard = 4, Exhaust = 8 }

/// <summary>
/// CardCmd.Upgrade of the cards of the play's owner in <paramref name="Piles"/> (Armaments+'s hand, Apotheosis' every pile, Drain Power's random
/// cards of the discard pile, Knife Trap's Shivs in the exhaust pile), as SimEngine.UpgradeCards follows it: the command runs no hook, so what it
/// changes is what the simulator reads of those cards later in the simulation. A card of yours you pick (Armaments') isn't one (decision #188),
/// nor a card the play makes (its class, type and tags are what's followed of it, and an upgrade changes none of them).
/// </summary>
/// <param name="Source">The card or potion whose code upgrades them (its class name), for what isn't followed.</param>
public sealed record UpgradeCardsAction(UpgradedPiles Piles, string Source) : SimAction
{
    /// <summary>Random cards of those piles (a roll: Drain Power's), not every one: which ones isn't known, so an upgrade read at the board for every card isn't followed (decision #363).</summary>
    public bool Random { get; init; }
    /// <summary>
    /// How many cards a roll of the discard pile's cards that can be upgraded upgrades (Drain Power's TakeRandom count, decision #683), where the pile's
    /// cards are read by whether they can be (SimDrawCard.Upgradable, PlainUpgradable): each way the roll can go is a branch (SimEngine.UpgradeRandomDiscarded).
    /// Null: the roll isn't followed (an upgrade of the piles makes what's taken from them unknown, decision #363).
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public int? RandomCount { get; init; }
    /// <summary>
    /// A card of the hand you pick (CardSelectCmd.FromHand's result: Armaments'): which one is yours to choose (decision #188), so a pick among the hand's
    /// lists (AutoHand, UnplayableHand) that one of them could be isn't known (decision #615). Nothing else of the hand changes.
    /// </summary>
    public bool Picked { get; init; }
    /// <summary>Whose cards, when not the play's owner's: the teammate a potion is thrown at (Blessing of the Forge, decision #920).</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public int? Player { get; init; }
    /// <summary>What it makes of the cards that teammate's hand could hold, where an end-of-turn pick of theirs could take one (decision #922); null: not read.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public UnseenUpgrade? Unseen { get; init; }
}

/// <summary>
/// A card of the play's owner's hand you pick made Ethereal (CardCmd.ApplyKeyword of CardKeyword.Ethereal: Sculpting Strike's, on a card not Ethereal on its
/// own), as SimEngine.EtherealInHand follows it: it exhausts as the turn ends (CombatManager's Ethereal exhaust, before the turn-end cards). A pick is a
/// card, never a particular one (decision #188).
/// </summary>
public sealed record EtherealInHandAction : SimAction;

/// <summary>
/// A card of the play's owner's hand you pick given Retain (CardCmd.ApplyKeyword of CardKeyword.Retain: Snap's, on a card without it), as
/// SimEngine.RetainInHand follows it: one more card that may keep Retain through the hand's flush as the turn ends (SimPlayer.MayRetain, decision #707).
/// Which card is a pick (decision #188), and none when the hand holds none.
/// </summary>
public sealed record RetainInHandAction : SimAction
{
    /// <summary>
    /// Retain given to the cards the play drew (main's Expertise: CardCmd.ApplySingleTurnRetain of each card its CardPileCmd.Draw returned), not to a pick:
    /// each card the play drew may keep it (decision #709: a drawn card counts by its profile, and these are given Retain after).
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool Drawn { get; init; }
}

/// <summary>
/// ArrowCmd.GainArrowSlot of the play's owner, <paramref name="Count"/> times (Quiver's): PlayerCombatState.GainArrow adds a slot whose arrow is there to
/// shoot (a new ArrowSlot starts Retrieved: AvailableArrowCount counts it), so one more arrow each (SimPlayer.Arrows). No hook runs.
/// </summary>
public sealed record GainArrowSlotsAction(int Count) : SimAction;

/// <summary>Your Osty dies (CreatureCmd.Kill: Sacrifice, Bone Shards), losing all his HP (Necro Mastery reacts).</summary>
public sealed record KillOstyAction : SimAction;

/// <summary>
/// OstyCmd.Summon of <paramref name="Amount"/> for a player (Bodyguard, Reanimate, Legion of Bone's each player), as SimEngine.Summon runs it.
/// </summary>
public sealed record SummonAction(int Amount) : SimAction
{
    /// <summary>The summoner (null: the play's player).</summary>
    public int? Player { get; init; }
}

/// <summary>CreatureCmd.Heal of <paramref name="Amount"/> on a player or their Osty (Not Yet, Spur), up to max HP (SimEngine.Heal).</summary>
public sealed record HealAction(int Amount) : SimAction
{
    /// <summary>The play's player's Osty, not the player.</summary>
    public bool Osty { get; init; }
    /// <summary>The player healed (a potion thrown at a teammate: decision #335); null: the play's player.</summary>
    public int? Player { get; init; }
}

/// <summary>
/// CreatureCmd.GainMaxHp of <paramref name="Amount"/> on a player (Feed, Fruit Juice): their max HP up by it (CreatureCmd.SetMaxHp), then a heal of
/// what it went up by (CreatureCmd.Heal), as SimEngine.GainMaxHp runs it.
/// </summary>
public sealed record GainMaxHpAction(int Amount) : SimAction
{
    /// <summary>The player who gains it (a potion thrown at a teammate); null: the play's player.</summary>
    public int? Player { get; init; }
}

/// <summary>Which cards of a player's a play's replays go to (AddReplaysAction, decision #434), as the code that sets their BaseReplayCount finds them.</summary>
public enum ReplaysTo
{
    /// <summary>The card the player picks from their hand (CardSelectCmd.FromHand: Transfigure): which one is their later decision (decision #167).</summary>
    PickedFromHand,
    /// <summary>A random card of their draw pile its code's filter lets through (Rng.CombatCardSelection.NextItem: Hidden Gem): a roll over the pile.</summary>
    RandomInDrawPile,
    /// <summary>Every card of theirs in the fight with a tag (PlayerCombatState.AllCards filtered by its Tags: Soldier's Stew's Strikes).</summary>
    Tagged,
}

/// <summary>
/// A card's play or a potion's use adding <paramref name="Count"/> to other cards' BaseReplayCount (decision #434: Hidden Gem, Transfigure, Soldier's Stew):
/// each plays that many times more whenever it's next played. In the turn simulated, that's a later play of one of those cards: an auto-play from the hand
/// (SimPlayer.AutoHand: its plays one more each), or from a pile, as SimEngine.AddReplays follows it.
/// </summary>
public sealed record AddReplaysAction(ReplaysTo To, int Count) : SimAction
{
    /// <summary>The tag the cards have (ReplaysTo.Tagged).</summary>
    public SimCardTag? Tag { get; init; }
    /// <summary>The player whose cards they are (a potion thrown at a teammate); null: the play's player.</summary>
    public int? Player { get; init; }
}

/// <summary>
/// A card's play setting one of the values of the power its PowerCmd.Apply just gave (decision #434: Monologue's monologuePower.DynamicVars.Strength.BaseValue =
/// its Power): the newest copy of an instanced power's (each copy keeps its own values) on the play's player.
/// </summary>
public sealed record SetAppliedPowerVarAction(PowerId Power, string Var, int Value) : SimAction
{
    /// <summary>The value is added to the one the copy has (base.DynamicVars["SelfDamage"].BaseValue++: Crimson Mantle's), not set (decision #435).</summary>
    public bool Adds { get; init; }
    /// <summary>
    /// The value is the block the play's last kept block gain came to (GainBlockAction.KeepsAmount: Toric Toughness's SetBlock(blockAmount), decision #567),
    /// not Value.
    /// </summary>
    public bool FromBlockGained { get; init; }
}

/// <summary>Which cards of a player's a play's cost change goes to (ChangeCostsAction, decision #435), as the code that changes their cost finds them.</summary>
public enum CostsOf
{
    /// <summary>Every card in the player's hand its code's filter lets through (a loop over PileType.Hand's cards: Enlightenment, Bullet Time, Expect a Fight).</summary>
    EveryInHand,
    /// <summary>A card the player picks (CardSelectCmd.FromHand: Transfigure, Touch of Insanity; from a pile into the hand: Liquid Memories): their later decision.</summary>
    Picked,
    /// <summary>A card the play makes itself (a copy, a card made of a class it names: Adaptive Strike's clone).</summary>
    MadeOfAClass,
}

/// <summary>How a play changes a card's cost (CardEnergyCost's local modifiers, decision #435), as the game's LocalCostModifier works it out.</summary>
public enum CostChange
{
    /// <summary>Set to <see cref="ChangeCostsAction.Amount"/> (LocalCostType.Absolute: SetThisCombat, SetThisTurnOrUntilPlayed, SetUntilPlayed, SetThisTurn).</summary>
    Set,
    /// <summary><see cref="ChangeCostsAction.Amount"/> added (LocalCostType.Relative: AddThisCombat, AddUntilPlayed, AddThisTurn, AddThisTurnOrUntilPlayed).</summary>
    Add,
    /// <summary>Free: its energy cost 0 and its star cost 0 (CardModel.SetToFreeThisTurn, SetToFreeThisCombat).</summary>
    Free,
    /// <summary>Set to a value the translation doesn't read: unknown wherever a cost of those cards is read.</summary>
    NotRead,
    /// <summary>
    /// Set to a roll, 0 to <see cref="ChangeCostsAction.Amount"/> - 1, each as likely and each card's its own (Snecko Oil's NextInt(4) for each card:
    /// decision #533): SimHandCard.RolledCosts, rolled where it's read.
    /// </summary>
    Roll,
}

/// <summary>
/// A card's play or a potion's use changing other cards' energy cost (decision #435: CardEnergyCost's local modifiers, CardModel.SetToFreeThisTurn): each
/// a modifier after the card's others, until it's played, the turn ends or the fight does. In the turn simulated those last alike until the card is played
/// (the turn's end clears them after its auto-plays: PlayerCombatState.EndOfTurnCleanup), so what changes is a later read of those cards' cost in it: the
/// cheapest card an auto-play from your hand picks, and Mummified Hand's pick (SimPlayer.AutoHand, UnplayableHand), as SimEngine.ChangeCosts follows it.
/// </summary>
public sealed record ChangeCostsAction(CostsOf Of, CostChange Change, int Amount) : SimAction
{
    /// <summary>The modifier counts only where it lowers the cost (LocalCostModifier.IsReduceOnly: Enlightenment's).</summary>
    public bool ReduceOnly { get; init; }
    /// <summary>Only the cards of this type (Expect a Fight's Attacks); null: every card.</summary>
    public SimCardType? Type { get; init; }
    /// <summary>The class of the card made (CostsOf.MadeOfAClass).</summary>
    public string? Made { get; init; }
    /// <summary>The player whose cards they are (a potion thrown at a teammate); null: the play's player.</summary>
    public int? Player { get; init; }
    /// <summary>
    /// The pick (CostsOf.Picked) is from a pile, not the hand (CardSelectCmd.FromCombatPile: Liquid Memories' from your discard pile), so the card changed is
    /// the one the play's take then puts into your hand (SimState.PlayPickedCost, decision #437).
    /// </summary>
    public bool FromPile { get; init; }
}
