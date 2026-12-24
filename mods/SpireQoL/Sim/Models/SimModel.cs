using System.Text.Json.Serialization;

namespace SpireQoL.Sim;

/// <summary>
/// A model's tab: a trigger (no number), or one with the amount it gives (block, damage, summon, the cards it draws, the energy it
/// gives: decision #132), or the cards it puts into your piles (CardsMade: Personal Hive's Dazed, decision #161).
/// </summary>
public enum TabKind { Trigger, Block, Damage, Summon, Draw, Energy, CardsMade }

/// <summary>
/// A card event the hooks see (AfterCardDrawn, AfterCardExhausted, AfterCardDiscarded, AfterCardGeneratedForCombat, AfterStarsGained,
/// AfterShuffle), one per card (or star). A card made is Generated whatever it is: its class and type are the event's card
/// (SimState.EventCard), which a hook tests as the game's code does (`card is Sadness`, `card.Type == CardType.Status`).
/// Each keeps its number: a play's script and a report's start state carry it (4 and 5 were a made Status and a made Sadness).
/// </summary>
public enum CardEvent { Drawn = 0, Exhausted = 1, Discarded = 2, Generated = 3, StarsGained = 6, StarsSpent = 7, Shuffled = 8, EnergySpent = 9, EnergyGained = 10, ArrowDislodged = 11 }

/// <summary>The game's ValueProp flags (MegaCrit.Sts2.Core.ValueProps), same values.</summary>
[Flags]
public enum SimProps
{
    None = 0,
    Unblockable = 2,
    Unpowered = 4,
    Move = 8,
    SkipHurtAnim = 0x10,
    FromArrow = 0x20,
}

public static class SimPropsExtensions
{
    /// <summary>Enum.HasFlag's test without its box (HasFlag boxes where the code isn't optimised, and props are asked on every hit).</summary>
    public static bool Has(this SimProps simProps, SimProps flag) => (simProps & flag) == flag;
    /// <summary>ValuePropExtensions.IsPoweredAttack: a Move that isn't Unpowered.</summary>
    public static bool IsPoweredAttack(this SimProps simProps) => simProps.Has(SimProps.Move) && !simProps.Has(SimProps.Unpowered);
    /// <summary>ValuePropExtensions.IsPoweredCardOrMonsterMoveBlock (the same test, for block).</summary>
    public static bool IsPoweredBlock(this SimProps simProps) => simProps.Has(SimProps.Move) && !simProps.Has(SimProps.Unpowered);
    public static bool IsCardOrMonsterMove(this SimProps simProps) => simProps.Has(SimProps.Move);
}

public enum SimCardType { None, Attack, Skill, Power, Status, Curse }

/// <summary>
/// A card's tags (the game's CardTag), as models read them. The adapter maps them by name: the game's enum differs between its
/// branches (main has no Wah, Cho, Ki or Shoot), and a game enum compiles into the mod as a number.
/// </summary>
public enum SimCardTag { Strike, Defend, Minion, OstyAttack, Shiv, Wah, Cho, Ki, Shoot }

/// <summary>A card's keyword (the game's CardKeyword, mapped by name: decision #481), as a keyword pass adds it (SimModel.TryModifyKeywordsInCombat).</summary>
public enum SimKeyword { None, Exhaust, Ethereal, Innate, Unplayable, Retain, Sly, Eternal }

/// <summary>The affliction on a card (the game's AfflictionModel classes, by name; Other for one this list doesn't know yet).</summary>
public enum SimAffliction { None, Bound, Entangled, Galvanized, Hexed, Ringing, Smog, Tainted, Other }

/// <summary>
/// The card a play, hit or block comes from, as models need it: its class name, type, tags, affliction, and a few flags. Immutable;
/// shared by every branch.
/// </summary>
public sealed record SimCard(string Name, SimCardType Type)
{
    public HashSet<SimCardTag> Tags { get; init; } = new();
    public SimAffliction Affliction { get; init; }
    /// <summary>
    /// What its own play adds to its damage or block for its later plays (decision #609, PlayGrowth.OwnOf: Claw's Increase), each play: a later play
    /// of it, or of every card of its class where <see cref="GrowsEveryCopy"/> (Claw's AllCards.OfType&lt;Claw&gt;()), has it on what was read
    /// (SimEngine.GrownBy). Not its enchantment's (Momentum's), which only its own replays have.
    /// </summary>
    public decimal Grows { get; init; }
    /// <summary>Its play's growth is on every card of its class in the fight (Claw, Maul), not only itself.</summary>
    public bool GrowsEveryCopy { get; init; }
    /// <summary>Its play changes its own numbers in a way that isn't read (Thrash: an exhausted card's damage): a later play of it isn't known.</summary>
    public bool GrowthUnread { get; init; }
    public bool Upgraded { get; init; }
    public bool Enchanted { get; init; }
    public bool Ethereal { get; init; }
    /// <summary>
    /// <see cref="Ethereal"/> only through a listener's keyword pass (Hex's on its owner's Hexed cards: decision #481), not of its own. A clone keeps a card's
    /// local keywords and its affliction, never a pass's (CardModel.DeepCloneFields), so a copy of it is Ethereal only while the pass makes it so: it joins
    /// your hand among SimPlayer.KeywordFading, the pass asked again as your turn ends (decision #819).
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool EtherealByPasses { get; init; }
    /// <summary>It gains block (CardModel.GainsBlock): Stretch binds to such a play (or one whose enchantment does: <see cref="EnchantmentGainsBlock"/>).</summary>
    public bool GainsBlock { get; init; }
    /// <summary>Its enchantment gains block on play (EnchantmentModel.GainsBlock, beta: Adroit's powered block).</summary>
    public bool EnchantmentGainsBlock { get; init; }
    /// <summary>Its cost when played (X costs: the energy spent), and its energy value (CardPlay.Resources.EnergyValue).</summary>
    public int Energy { get; init; }
    public bool CostsX { get; init; }
    /// <summary>Stars it spends when played (CardPlay.Resources.StarsSpent).</summary>
    public int Stars { get; init; }
    /// <summary>Its star cost is X (Chemical X boosts it too).</summary>
    public bool StarCostX { get; init; }
    /// <summary>It exhausts itself once played (the Exhaust keyword, added ones included).</summary>
    public bool ExhaustsSelf { get; init; }
    /// <summary>
    /// It exhausts where an auto-play doesn't play it, though not where it's played: a Power with the Exhaust keyword (Goopy's on it) or Havoc's
    /// ExhaustOnNextPlay. Played, a Power goes nowhere, so <see cref="ExhaustsSelf"/> is false for it; CardModel.MoveToResultPileWithoutPlaying asks the
    /// keyword and the flag alone (decision #822).
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool ExhaustsUnplayedOnly { get; init; }
    /// <summary>A copy made by a replay (CardModel.IsDupe): Feral doesn't return it.</summary>
    public bool Dupe { get; init; }
    /// <summary>Whom it's aimed at (its TargetType: one enemy, every enemy, a random one; None for any other): Tag Team's test.</summary>
    public SimPlay.Target Targets { get; init; }
    /// <summary>The energy its own exhaust gives its owner (its AfterCardExhausted: Drum of Battle's), when a model sends it to the exhaust pile.</summary>
    public int ExhaustEnergy { get; init; }
    /// <summary>How many times its own exhaust's hook gains <see cref="ExhaustEnergy"/>, read from its code (decision #536: CardEnergy.ExhaustTimesOf).</summary>
    public SimExhaustTimes ExhaustTimes { get; init; }
    /// <summary>
    /// The plays its enchantment adds as read at the board (GetEnchantedReplayCount), for its own exhaust's GeneratePlayCount (decision #534): its own
    /// play may change them before it (Glam is spent by it), so where any, that exhaust's energy is unknown.
    /// </summary>
    public int ExhaustReplays { get; init; }
    /// <summary>It can still be upgraded (Razor Tooth).</summary>
    public bool Upgradable { get; init; }
    /// <summary>Another card in your hand still costs energy or stars (Mummified Hand has something to make free).</summary>
    public bool OthersInHandCost { get; init; }
    /// <summary>Which card in hand it is (SimHandCard.Id), 0 = none.</summary>
    public int HandId { get; init; }
    /// <summary>
    /// Its class is a roll's (a card made at random of a type: Calamity's CardFactory.GetForCombat): only its type is known, so a test of its class
    /// makes a simulation unknown.
    /// </summary>
    public bool RandomClass { get; init; }
    /// <summary>
    /// A card known by what the simulation follows of it, not its class: one your pick took, as its draw-pile profile has it (decision #444:
    /// SimEngine.PickedCard), one a roll or a take of your whole hand took, a take's of a type, an Ethereal card exhausting as your turn ends (decision #445):
    /// its type where a listener on the board reads it (None: not read), Ethereal where that's followed; a test of its class, or of a type it doesn't carry,
    /// is unknown.
    /// </summary>
    public bool Picked { get; init; }
    /// <summary>
    /// A card taken known by its type alone (a take of one type with your hand's cards not read: SimEngine.TakenEvents), so whether it's Ethereal isn't
    /// followed: a copy of it (Burning Sticks') may or may not exhaust as your turn ends. Every other card's <see cref="Ethereal"/> is followed.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool EtherealUnread { get; init; }

    /// <summary>Its dynamic values a model reads (Heavy Shot's AimMultiplier...), by the game's var name.</summary>
    public IReadOnlyDictionary<string, decimal> Vars { get; init; } = new Dictionary<string, decimal>();

    /// <summary>
    /// Its enchantment, as the engine runs it from its class's code after each play's own effects (CardModel.OnPlayWrapper: the card's OnPlay,
    /// then its enchantment's): null for none.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public SimEnchantment? Enchantment { get; init; }

    public bool Is(SimCardTag tag) => Tags.Contains(tag);
}

/// <summary>
/// A card's enchantment (decision #217): its class, its amount (EnchantmentModel.Amount) and its own state its code reads and stores (its Status:
/// Swift and Sown turn themselves off after their card's first play), as the game has them when the card is played. The engine runs its read
/// programs (ModelKind.Enchantment) on its card's plays; its state through the play is kept in its owner's fields, under its card.
/// </summary>
public sealed record SimEnchantment(string Name, int Amount)
{
    /// <summary>Its own state as the game has it (its fields and properties its code reads: "Status" 0 Normal, 1 Disabled).</summary>
    public NamedCounts Fields { get; init; } = NamedCounts.Empty;

    /// <summary>
    /// The captured terms of a block its card gains (the game's own math for the sources the simulator doesn't model, and the enchantment's own:
    /// SimReaders.Block), for a block its code gains (Adroit's). Null: none captured.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public CapturedTerms? BlockTerms { get; init; }
}

/// <summary>A tab judged on how the turn ends (SimModel.OutcomeTab): crossed or plain, and whether one play's outcome sets it off.</summary>
/// <param name="InBranch">
/// Whether one branch sets it off, for a warning's chance (decision #159: the share of the outcomes that do); null when the rule
/// can't be told branch by branch (no chance shown then).
/// </param>
/// <param name="InSome">
/// For a bonus (set off in every outcome: SetOff), whether some outcome of one play sets it off, so the checks accept its flash there
/// (Gremlin Horn on a kill that only some rolls make); null: SetOff alone.
/// </param>
/// <param name="InPlay">
/// The play itself sets it off, so it flashes while the play resolves and the play check holds it to that (a kill's Gremlin Horn).
/// False for an effect the play only makes certain for later: the end of your turn (Parrying Shield) or the enemy turn (Imbalanced,
/// stunned when its hit is fully blocked), which the play check can't see; the turn's own check holds those.
/// </param>
/// <param name="Change">
/// What one branch does to a bonus against ending the turn now (a payout decided where it's paid: decision #239), as the direction its source's
/// settings row can show (TabShows: sets it up, gives it up, makes it smaller); null for a rule with one direction only. With it, the tab is
/// judged on the branches whose change the row shows (CardTabs.FromRule): <see cref="Harmful"/> says which side the rule is on.
/// </param>
/// <param name="ChanceOf">
/// A warning's chance worked out from the outcome as a whole, where no one end-of-turn branch can tell it (decision #432: the HP the play leaves you
/// on, SimOutcome.PlayEnds); used in place of <see cref="InBranch"/>.
/// </param>
/// <param name="HeldEvery">
/// For a warning the game shows as its source's own flash during the play (Red Skull's code flashes as it takes its Strength back): whether every
/// outcome sets it off, so the play check holds the play to that flash. Null: a warning is held to no flash (it gives up what the game shows otherwise).
/// For a bonus (decision #570): whether the outcome has it set off by the time the play ends (a stun the play's hit makes), where the rule's
/// <see cref="SetOff"/> also counts what comes after it (a stun at the enemies' turn start); held where both are. Null: held where it's set off.
/// </param>
/// <param name="EndingNow">
/// For a warning that tells each branch's change (<see cref="Change"/>) where ending the turn now doesn't keep the bonus in every outcome (decision
/// #522): ending the turn now's outcome, against which a play is judged. The play sets it off where it lowers the chance of keeping the bonus, and
/// its chance is how much it lowers it (CardTabs.Shown). Null: ending now keeps it in every outcome, so a play sets it off where some outcome loses it.
/// </param>
/// <param name="Warning">
/// For a bonus whose ending now isn't certain (decision #522): its warning side (a rule with <see cref="EndingNow"/>), judged first; where some aim
/// sets it off, it shows in place of this rule's tab (CardTabs.Add).
/// </param>
public sealed record OutcomeRule(bool Harmful, Func<SimOutcome, bool> SetOff, Func<SimState, bool>? InBranch = null, Func<SimOutcome, bool>? InSome = null, bool InPlay = true,
    Func<SimState, TabShows>? Change = null, Func<SimOutcome, SimChance>? ChanceOf = null, Func<SimOutcome, bool>? HeldEvery = null, SimOutcome? EndingNow = null,
    OutcomeRule? Warning = null);

/// <summary>One card play as the hooks see it (the game's CardPlay): the card, its target, and which play of how many.</summary>
public sealed record SimCardPlay(SimCard Card, int Owner, [property: JsonConverter(typeof(CreatureIdJson))] int Target, int PlayIndex, int PlayCount, bool AutoPlay)
{
    /// <summary>What this play is the first of this turn among its player's plays, set as it starts (SimKeys.FirstThisTurn's bits).</summary>
    public int FirstThisTurn { get; init; }

    /// <summary>
    /// Which completion of its player's three melodies it's in, set as it starts (SimKeys.MelodyCompletion: MelodyCmd.AllMelodiesCompletion(cardPlay),
    /// v0.115.0, decision #763); null where they don't hold all three with it.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int? MelodyCompletion { get; init; }

    /// <summary>
    /// Which card play of the simulation it is (the game's CardPlay: every play of a replay shares it, a card played inside it has its own), set as
    /// its first play starts: what a model binds to the card played (its own data keyed by cardPlay.Card) is this card play's (decision #267).
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int Serial { get; init; }
}

/// <summary>A damage calculation's inputs (Hook.ModifyDamage): who deals it to whom, its props, and the card it's from.</summary>
public sealed record DamageCtx(int? Dealer, int Target, SimProps Props, SimCard? Card, SimCardPlay? Play)
{
    /// <summary>
    /// A preview of a poison tick, not a damage dealt (v0.115.0's DamagePreviewTiming.Poison, which PoisonPower's preview passes the HP-loss pipeline:
    /// Hardened Shell caps it at its whole amount, decision #761). Every damage the simulator deals is DamagePreviewTiming.None.
    /// </summary>
    public bool PoisonPreview { get; init; }
}

/// <summary>A block calculation's inputs (Hook.ModifyBlock): who gains it, its props, and the card it's from.</summary>
public sealed record BlockCtx(int Target, SimProps Props, SimCard? Card, SimCardPlay? Play);

/// <summary>An attack (AttackCommand) for BeforeAttack and AfterAttack: its id in this simulation, who makes it, its props and card.</summary>
public sealed record AttackInfo(int Id, int Dealer, SimProps Props, SimCard? Card)
{
    /// <summary>
    /// The creature it's aimed at alone (AttackCommand.SingleTarget, which the command's Targeting sets): an attack's at one enemy (a card's at its
    /// target, Memento Mori's at the least-HP enemy, Osty's); Who.None for one at every opponent or at random ones (TargetingAllOpponents,
    /// TargetingRandomOpponents), a monster's (FromMonster aims at every opponent) and an attack context's (AttackCommand.CreateContextAsync: every opponent).
    /// </summary>
    public int SingleTarget { get; init; } = Who.None;
}

/// <summary>
/// A damage event (DamageResult) for the hooks around it. <paramref name="FullyBlocked"/>: DamageResult.WasFullyBlocked, as
/// CreatureCmd.GetDamageResults works it out: a damage that isn't Unblockable, on a target with block before it or whose block took some, and no
/// HP lost after the HP-loss pipeline (its receiver's: Osty's when he takes it, so a hit Osty takes isn't); a pet's own result (a redirect's) never is.
/// </summary>
public sealed record DamageEvent(int? Dealer, int Target, SimProps Props, SimCard? Card, int Total, int Blocked, int Unblocked, bool Killed, bool FullyBlocked = false);

/// <summary>
/// One damage result of the attack in progress (AttackCommand.Results: one list per hit, one result per creature the hit landed on), as SimState keeps
/// them (decision #421): the hit it's of, whom it landed on, the HP it took past block, and the results before it (null: it's the first).
/// </summary>
internal sealed record AttackResult(int Hit, int Receiver, int Unblocked, AttackResult? Earlier)
{
    /// <summary>
    /// A listener asks each hit's results (decision #422: SimModel.ReadsAttackHits), not only each creature's first: a branch's key holds every result
    /// (Hash).
    /// </summary>
    public bool EachHit { get; init; }

    /// <summary>The hits that have results, in order (AttackCommand.Results' lists: HookItems.AttackHits).</summary>
    internal static List<int> Hits(AttackResult? latest)
    {
        var hits = new List<int>();
        for (var result = latest; result != null; result = result.Earlier)
            if (!hits.Contains(result.Hit)) hits.Add(result.Hit);
        hits.Sort();
        return hits;
    }

    /// <summary>The creatures hit <paramref name="hit"/> landed on, in the order they took it (that hit's list of results: HookItems.HitResults).</summary>
    internal static List<int> ReceiversOf(AttackResult? latest, int hit)
    {
        var receivers = new List<int>();
        for (var result = latest; result != null; result = result.Earlier)
            if (result.Hit == hit) receivers.Insert(0, result.Receiver);
        return receivers;
    }

    /// <summary>Hit <paramref name="hit"/>'s result on <paramref name="receiver"/> (its first, should it have two), or null.</summary>
    internal static AttackResult? OfHitOn(AttackResult? latest, int hit, int receiver)
    {
        AttackResult? first = null;
        for (var result = latest; result != null; result = result.Earlier)
            if (result.Hit == hit && result.Receiver == receiver) first = result;
        return first;
    }

    /// <summary>The first result on <paramref name="receiver"/> (FirstOrDefault(SelectMany(command.Results, r =&gt; r), r =&gt; r.Receiver == receiver)), or null: none.</summary>
    internal static AttackResult? FirstOn(AttackResult? latest, int receiver)
    {
        AttackResult? first = null;
        for (var result = latest; result != null; result = result.Earlier)
            if (result.Receiver == receiver) first = result;
        return first;
    }

    /// <summary>
    /// Mixes into a branch's key what a model can ask of the results (HookFact.AttackResultOn, AttackUnblockedOn: each creature's first result and the HP
    /// it took), in no order: branches whose hits landed in another order but leave every first result the same are one.
    /// </summary>
    internal static void Hash(AttackResult? latest, ref BranchKey key)
    {
        if (latest == null) return;
        var mixed = 0;
        for (var result = latest; result != null; result = result.Earlier)
            // Every result by its hit where a listener asks each hit's (decision #422); else each creature's first.
            if (latest.EachHit) mixed += HashCode.Combine(result.Hit, result.Receiver, result.Unblocked);
            else if (ReferenceEquals(FirstOn(latest, result.Receiver), result)) mixed += HashCode.Combine(result.Receiver, result.Unblocked);
        key.Add(-91);
        key.Add(mixed);
    }
}

/// <summary>What a creature id names (Who.KindOf); None: no creature (Who.None). Pet: a pet the simulator keeps other than your Osty (Who.PetOf).</summary>
public enum CreatureKind { You, Teammate, YourOsty, Enemy, None, Pet }

/// <summary>The pets the simulator keeps for each player (PlayerCmd.AddPet's creatures): Osty (OstyCmd.Summon) and Wuppy (the Wuppy relic's).</summary>
public enum PetKind { Osty, Wuppy }

/// <summary>
/// Creature ids: one number for any creature, the only one the simulator uses (hooks need an owner, a target, a dealer). Enemies
/// are their SimEnemy.Id (0 and up), you are -1, teammate k (SimState.Teammates[k]) is -2 - k, a player's pets each their own (PetOf):
/// your Osty -100, your Wuppy -200, teammate k's -101 - k and -201 - k. Look a player up by id with SimState.Player.
/// </summary>
public static class Who
{
    public const int You = -1;
    /// <summary>
    /// No one: a play aimed at no creature (a card with no target, or an enemy-aimed one with no enemy to aim at). A card is never
    /// aimed at you, and this is no creature's id, so "aimed at no one" can't be read as you.
    /// </summary>
    public const int None = int.MinValue;
    /// <summary>
    /// The creature making the move, in the moves of a monster read before it joins (decision #599: SimAdapter.MonsterRules, its own id not yet given): a
    /// step on itself (Tough Egg's hatch, Gas Bomb's kill of itself) names it so, and the projection gives the move to it with its id in its place
    /// (SimEngine.OnCreature). Never a creature's id in a state.
    /// </summary>
    public const int Itself = int.MinValue + 1;
    /// <summary>Your Osty: his powers are his own (SimPlayer.OstyPowers), listening at his place among the creatures.</summary>
    public const int YourOsty = -100;
    /// <summary>The first id of a player's pets of a kind (you: PetBase + kind's offset; teammate k: one less for each).</summary>
    private const int OstyBase = -100, WuppyBase = -200, PetsPerKind = 100;
    public static int Teammate(int teammateIndex) => -2 - teammateIndex;
    public static CreatureKind KindOf(int id) => id >= 0 ? CreatureKind.Enemy : id == You ? CreatureKind.You : id == YourOsty ? CreatureKind.YourOsty
        : id is None or Itself ? CreatureKind.None : IsPet(id) ? CreatureKind.Pet : CreatureKind.Teammate;
    public static bool IsEnemy(int id) => id >= 0;
    public static bool IsPlayer(int id) => KindOf(id) is CreatureKind.You or CreatureKind.Teammate;

    /// <summary>A player's pet of a kind: its id (your Osty is YourOsty).</summary>
    public static int PetOf(int player, PetKind kind) => (kind == PetKind.Osty ? OstyBase : WuppyBase) - (player == You ? 0 : 1 + TeammateIndex(player));

    /// <summary>A player's Osty's id (PetOf with Osty).</summary>
    public static int OstyOf(int player) => PetOf(player, PetKind.Osty);

    /// <summary>The id names one of the pets the simulator keeps.</summary>
    public static bool IsPet(int id) => id is <= OstyBase and > OstyBase - PetsPerKind or <= WuppyBase and > WuppyBase - PetsPerKind;

    /// <summary>Which kind of pet the id names (an id that names none: Osty, never asked).</summary>
    public static PetKind PetKindOf(int id) => id <= WuppyBase ? PetKind.Wuppy : PetKind.Osty;

    /// <summary>The pet's player (its PetOwner): you or a teammate; Who.None for an id that names no pet.</summary>
    public static int PetOwnerOf(int id)
    {
        if (!IsPet(id)) return None;
        var index = (PetKindOf(id) == PetKind.Wuppy ? WuppyBase : OstyBase) - id;
        return index == 0 ? You : Teammate(index - 1);
    }

    /// <summary>The teammate index of a player id (SimState.Teammates[k]); -1 for anything else.</summary>
    public static int TeammateIndex(int id) => KindOf(id) == CreatureKind.Teammate ? -2 - id : -1;

    /// <summary>
    /// Every player's id in player order, with you at your place among your teammates (the order the game runs players in: hook
    /// listeners, turn ends, hits on every player). Made once per team shape, so reading it allocates nothing.
    /// </summary>
    public static int[] InPlayerOrder(int teammates, int teammatesBeforeYou)
    {
        if (teammates >= Orders.Length) return Order(teammates, teammatesBeforeYou);
        var before = Math.Clamp(teammatesBeforeYou, 0, teammates);
        return Orders[teammates][before];
    }

    private static readonly int[][][] Orders = Enumerable.Range(0, 4)
        .Select(teammates => Enumerable.Range(0, teammates + 1).Select(before => Order(teammates, before)).ToArray()).ToArray();

    private static int[] Order(int teammates, int before)
    {
        before = Math.Clamp(before, 0, teammates);
        var order = new int[teammates + 1];
        for (var teammateIndex = 0; teammateIndex < before; teammateIndex++) order[teammateIndex] = Teammate(teammateIndex);
        order[before] = You;
        for (var teammateIndex = before; teammateIndex < teammates; teammateIndex++) order[teammateIndex + 1] = Teammate(teammateIndex);
        return order;
    }
}

/// <summary>
/// A relic, power or enemy effect the simulator models (docs/SIMULATOR.md): the game hooks it overrides, written from its
/// decompiled body. Models hold no state of their own: their numbers live in the state (the creature's PowerSet, a player's
/// relic counters), so a branch copies only numbers. A hook returns the branches after it (one, unless it's random) and
/// never changes anything but the state it's given (or its copies).
/// </summary>
public abstract class SimModel
{
    /// <summary>
    /// The game's class name (StrengthPower, PenNib...): a model is named after the class it models, so this is its own class name
    /// unless it says otherwise (the one entry two models share, or a name the game doesn't have).
    /// </summary>
    public virtual string Name => _name;

    private readonly string _name;

    /// <summary>Its own entry on a creature, when it's a power (its PowerSet entry: amount and data).</summary>
    protected PowerId ThisPower => new(Name);

    /// <summary>Its own entry on a player, when it's a relic (its RelicSet entry: counter and flag).</summary>
    protected RelicId ThisRelic => new(Name);

    /// <summary>It flashes when it changes a damage amount (the game's AfterModifyingDamageAmount: Slow, Hard to Kill...).</summary>
    public virtual bool FlashesOnDamageModified => false;

    /// <summary>
    /// It upgrades the card being played (CardCmd.Upgrade of cardPlay.Card: Razor Tooth): the adapter reads that card's upgraded copy for a replay's
    /// later plays (SimPlay.Upgraded).
    /// </summary>
    public virtual bool UpgradesCardInPlay => false;

    /// <summary>
    /// Its code asks the attack's results (decision #421: HookFact.AttackResultOn, AttackUnblockedOn): an attack keeps them (SimState.AttackResults) only
    /// while a listener asks, so a fight with none keeps no record and merges its branches as before.
    /// </summary>
    public virtual bool ReadsAttackResults => false;

    /// <summary>Its code asks each hit's results (decision #422: HookItems.AttackHits, HitResults): a branch's key then holds every result, by its hit.</summary>
    public virtual bool ReadsAttackHits => false;

    /// <summary>
    /// A power each application of which is a copy of its own, with its own amount and values (PowerInstanceType.Instanced: each
    /// Monologue or The Bomb played). Its Powers entry holds them merged (amounts added), so its model must say how its copies act:
    /// each on its own counter (the frozen counter models' list), on their values' total (VarTotal), or all the same. Its AfterApplied runs for
    /// every copy. InstancedPowerTests holds this to the game's InstanceType.
    /// </summary>
    public virtual bool Instanced => false;

    /// <summary>
    /// A card's own hooks (a CardListener, or a card class read from its code: ModelKind.Card, decision #500): it listens only from a player's piles
    /// (SimPlayer.Cards), and a power's or relic's model never from there.
    /// </summary>
    public virtual bool ListensAsACard => false;

    /// <summary>
    /// A card's own <paramref name="hook"/> (SimHookOf's name) that runs for each copy wherever it is (decision #549: ReadModel.RunPileCopies): the first such
    /// class of an owner a hook reaches runs every such class's copies in the game's order of their cards, and the engine passes over the others (decision #550).
    /// </summary>
    public virtual bool RunsForEachPileCopy(string hook) => false;

    /// <summary>
    /// The collections of its game class's own data a hand-written model keeps (decisions #326, #328), read by the adapter into its holder's fields:
    /// one keyed by creature, each entry under its creature (SimKeys.PerCreature: a dictionary's amount, Possess Strength's stolenStrength; a set's
    /// 1, Dampen's casters); any other by its count (SimKeys.OwnDataCount: Dampen's downgraded cards).
    /// </summary>
    public virtual IReadOnlyList<string> OwnData => Array.Empty<string>();

    /// <summary>
    /// Its tab on a card whose play makes it fire (from the play log; the amount from what it logged): a trigger, or the block,
    /// damage or summon it adds. Null: no tab from the log (its tab, if any, comes from the outcome comparisons).
    /// </summary>
    public virtual TabKind? Tab => null;
    /// <summary>
    /// A tab judged on how the turn ends instead of on what fires during the play: given the turn ended now (<paramref name="now"/>,
    /// from <paramref name="start"/>), the rule one play's outcome must pass for the tab to show, or null when there's none for this
    /// source here (it happens anyway, or never can). The tab shows when some aim passes it, with the aim marker when not every aim
    /// does; a bonus needs every branch of an aim (InEvery), a warning one branch (InSome). Rules shared by several sources are in
    /// Models/OutcomeModels.cs (OutcomeRules).
    /// </summary>
    /// <param name="owner">Whose source it is: an enemy's id for its powers, a player's for theirs and their relics.</param>
    public virtual OutcomeRule? OutcomeTab(SimState start, SimOutcome now, int owner) => null;

    /// <summary>It has a tab judged on how the turn ends (<see cref="OutcomeTab"/>).</summary>
    public bool JudgedOnOutcome => Overrides(nameof(OutcomeTab));

    /// <summary>Its tab is crossed (a warning: it helps the enemy, hurts you, or gives up a bonus), shown when it fires in some branch.</summary>
    public virtual bool Harmful => false;

    /// <summary>
    /// The classes of the cards it makes into its target's hand (decision #364: Withering Presence's Wither), for the board to read their profiles
    /// (SimPlayer.MadeCards): what each does in hand as the turn ends, and its Ethereal.
    /// </summary>
    public virtual IReadOnlyList<string> CardsMadeIntoHand => Array.Empty<string>();
    /// <summary>
    /// Its tab is crossed for this owner (an enemy's id, a player's): a hand-written model's crossing is its own (<see cref="Harmful"/>); a
    /// read model's is by whose side its effect helps (ReadModel.HarmfulFor).
    /// </summary>
    public virtual bool HarmfulFor(int owner) => Harmful;

    protected static IEnumerable<SimState> One(SimState state) => new[] { state };

    private readonly HashSet<string> _overrides;

    protected SimModel()
    {
        _name = GetType().Name;
        // The hooks this model overrides (here or in a base class of its own): the engine calls only those.
        _overrides = GetType().GetMethods(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance)
            .Where(method => method.IsVirtual && method.DeclaringType != typeof(SimModel) && method.GetBaseDefinition().DeclaringType == typeof(SimModel))
            .Select(method => method.Name).ToHashSet();
        ListensToDamage = DamageHooks.Any(_overrides.Contains);
    }

    /// <summary>
    /// A model of the game class <paramref name="name"/> whose hooks are the ones its own code answers (a model read from the game's code,
    /// ReadModel: the engine calls it only for those, as it calls a hand-written model only for the ones it overrides).
    /// </summary>
    protected SimModel(string name, IEnumerable<string> hooks)
    {
        _name = name;
        _overrides = hooks.ToHashSet();
        ListensToDamage = DamageHooks.Any(_overrides.Contains);
    }

    private static readonly string[] DamageHooks =
    {
        nameof(ModifyDamageCap), nameof(BeforeDamageReceived), nameof(AfterBlockBroken), nameof(ModifyHpLostBeforeOsty),
        nameof(ModifyHpLostBeforeOstyLate), nameof(ModifyHpLostAfterOsty), nameof(ModifyHpLostAfterOstyLate),
        nameof(AfterModifyingHpLost), nameof(AfterDamageGiven), nameof(AfterDamageReceived), nameof(AfterCurrentHpChanged),
    };

    /// <summary>It overrides this hook (by name): the engine skips models that don't listen to a hook.</summary>
    public bool Overrides(string hook) => _overrides.Contains(hook);

    /// <summary>
    /// It may act in this turn's-end or turn's-start hook as the enemies' side's turn ends or starts (SimEngine.EnemyTurnEnd, EnemyTurnStart), for this
    /// owner. A hook whose code acts only for its owner taking part (participants.Contains(base.Owner)) can't for a creature of the players' side,
    /// which isn't among the enemies: the engine skips a hook no listener may act in there, as it skips one no listener overrides. Asked of
    /// <paramref name="state"/> as the hook starts there: a step that waits on a field of the model's own reads it there (decision #635).
    /// </summary>
    public virtual bool MayActOnTheEnemiesSide(SimState state, string hook, int owner) => Overrides(hook);

    /// <summary>It acts inside damage (SimEngine.Damage): without such a model, damage takes the plain path.</summary>
    public bool ListensToDamage { get; }

    /// <summary>
    /// Its damage and block terms read only what a set of plays in any order keeps as it was (decision #679, SimEngine.ListenersBlindToOrder): the
    /// powers on the creatures, the damage's or block's own card, props, dealer and target, its own fields and numbers, never a count of the turn's
    /// plays, a creature's HP or block, or the play's place. False for a hand-written model (none has a term); a read model's from its terms' code.
    /// </summary>
    public virtual bool TermsReadOnlyWhatPlaysKeep => false;

    // ---- pipelines (pure: read the state, change nothing)

    public virtual decimal ModifyDamageAdditive(SimState state, int owner, DamageCtx damage) => 0m;
    public virtual decimal ModifyDamageMultiplicative(SimState state, int owner, DamageCtx damage) => 1m;
    public virtual decimal ModifyDamageMultiplicativeLate(SimState state, int owner, DamageCtx damage) => 1m;
    public virtual decimal ModifyDamageCap(SimState state, int owner, DamageCtx damage) => decimal.MaxValue;
    public virtual decimal ModifyBlockAdditive(SimState state, int owner, BlockCtx block) => 0m;
    public virtual decimal ModifyBlockMultiplicative(SimState state, int owner, BlockCtx block) => 1m;
    /// <summary>
    /// Hook.ModifyPowerAmountGiven's additive pass: what a model adds to a power's amount as <paramref name="applier"/> gives it to <paramref name="target"/>
    /// (Snecko Skull's Poison), each listener in turn on the amount so far. Pure.
    /// </summary>
    public virtual int ModifyPowerAmountGivenAdditive(SimState state, int owner, PowerId power, int amount, int applier, int target, bool debuff) => 0;
    /// <summary>Hook.ModifyPowerAmountGiven's multiplicative pass, after every listener's additive one. Pure.</summary>
    public virtual decimal ModifyPowerAmountGivenMultiplicative(SimState state, int owner, PowerId power, int amount, int applier, int target, bool debuff) => 1m;
    /// <summary>
    /// A hand-written model's answer in the multiplicative pass, as the amount it leaves (Unsettling Lamp's doubling: its own bookkeeping as it
    /// decides).
    /// </summary>
    public virtual int ModifyPowerAmountGiven(SimState state, int owner, PowerId power, int amount, int? applier, int target, bool debuff) => amount;
    /// <summary>Hook.AfterModifyingPowerAmountGiven: told to the models whose term changed a power's amount given (Snecko Skull's flash).</summary>
    public virtual void AfterModifyingPowerAmountGiven(SimState state, int owner, PowerId power) { }
    /// <summary>
    /// Hook.ModifyPowerAmountReceived's pass: true when the model changes a power's amount as it lands on <paramref name="target"/>, the amount it
    /// leaves in <paramref name="modified"/> (Ruined Helmet's doubled first Strength, Artifact's 0), each listener in turn on the amount so far.
    /// <paramref name="powerTarget"/>: the power's own Target (what its IsVisible asks), Who.None for none, null where it isn't known. Pure, but
    /// for the state marked unknown where its code asks what isn't known (SimState.Unmodelled).
    /// </summary>
    public virtual bool TryModifyPowerAmountReceived(SimState state, int owner, PowerId power, int amount, int applier, int target, bool debuff, int? powerTarget, out int modified)
    {
        modified = amount;
        return false;
    }
    /// <summary>Hook.AfterModifyingPowerAmountReceived: told to the models whose Try changed a power's amount received (Ruined Helmet's flag spent).</summary>
    public virtual void AfterModifyingPowerAmountReceived(SimState state, int owner, PowerId power) { }
    /// <summary>
    /// Hook.ModifyEnergyCostInCombat's first pass (CardEnergyCost.GetWithModifiers, after the card's local modifiers): true when the model changes the
    /// cost of <paramref name="costed"/> so far, the cost it leaves in <paramref name="modified"/> (Curious' Powers 1 less), each listener in turn on
    /// the cost so far. Pure (SimEngine.HandCost).
    /// </summary>
    public virtual bool TryModifyEnergyCostInCombat(SimState state, int owner, SimCostedCard costed, int cost, out int modified)
    {
        modified = cost;
        return false;
    }
    /// <summary>Hook.ModifyEnergyCostInCombat's second pass, after every listener's first (Corruption's Skills, the free-card powers: 0). Pure.</summary>
    public virtual bool TryModifyEnergyCostInCombatLate(SimState state, int owner, SimCostedCard costed, int cost, out int modified)
    {
        modified = cost;
        return false;
    }
    /// <summary>
    /// Hook.ModifyStarCost (CardModel.GetStarCostWithModifiers, after the card's own CurrentStarCost): true when the model changes the star cost of
    /// <paramref name="costed"/> so far, the cost it leaves in <paramref name="modified"/> (Void Form's and Brilliant Scarf's free cards: 0), each listener
    /// in turn on the cost so far. Pure (SimEngine.HandStarCost).
    /// </summary>
    public virtual bool TryModifyStarCost(SimState state, int owner, SimCostedCard costed, int cost, out int modified)
    {
        modified = cost;
        return false;
    }
    /// <summary>
    /// Hook.ModifyKeywordsInCombat (CardModel.Keywords' Global source, decision #481): the keyword the model adds to <paramref name="costed"/>'s
    /// (Hex's Ethereal on its owner's Hexed cards), None for none. Pure (SimEngine.KeywordAdded).
    /// </summary>
    public virtual SimKeyword TryModifyKeywordsInCombat(SimState state, int owner, SimCostedCard costed) => SimKeyword.None;

    // ---- hooks (may branch)

    public virtual IEnumerable<SimState> BeforeCardPlayed(SimState state, int owner, SimCardPlay play) => One(state);
    public virtual IEnumerable<SimState> AfterCardPlayed(SimState state, int owner, SimCardPlay play) => One(state);
    /// <summary>
    /// Hook.AfterCardPlayed's second pass (AfterCardPlayedLate: every listener's, after every listener's AfterCardPlayed, for each play of a card play):
    /// only cards' own hooks override it (decision #549: Make It So's and Right Hand Hand's return to their owner's hand).
    /// </summary>
    public virtual IEnumerable<SimState> AfterCardPlayedLate(SimState state, int owner, SimCardPlay play) => One(state);
    /// <summary>
    /// Not a game hook: once a play has fully resolved (every AfterCardPlayed, whatever their order, and what follows the play), for a
    /// tab judged on what the play leaves rather than on a moment inside it (Pael's Tears: the energy left). <paramref name="player"/>:
    /// who played it.
    /// </summary>
    public virtual IEnumerable<SimState> AfterPlayResolved(SimState state, int owner, int player) => One(state);
    /// <summary>
    /// Hook.AfterHandEmptied (decision #436): <paramref name="player"/>'s hand holds nothing once their card's play or potion's use has resolved
    /// (CombatManager.CheckForEmptyHand, as SimEngine.HandEmptied tells it).
    /// </summary>
    public virtual IEnumerable<SimState> AfterHandEmptied(SimState state, int owner, int player) => One(state);
    // ---- damage-time hooks: deterministic, run inside the damage itself (SimEngine.Damage), so every source of damage
    // (hits, procs, orbs, end of turn) gets them

    public virtual void BeforeDamageReceived(SimState state, int owner, DamageCtx damage, int amount) { }
    public virtual void AfterDamageGiven(SimState state, int owner, DamageEvent hit) { }
    public virtual void AfterDamageReceived(SimState state, int owner, DamageEvent hit) { }
    /// <summary>
    /// Hook.AfterCurrentHpChanged: <paramref name="creature"/>'s HP changed by <paramref name="delta"/> (SimEngine.TellHpChanged, decision #424): a damage
    /// result's loss (inside the damage, before AfterDamageGiven), a kill's, a heal's amount asked (decision #342), an HP set. Runs on the state given.
    /// </summary>
    public virtual void AfterCurrentHpChanged(SimState state, int owner, int creature, int delta) { }
    /// <summary>A creature's block went from above 0 to 0 (AfterBlockBroken: Burrowed).</summary>
    /// <param name="breaker">Who dealt the damage that broke it (null: no one).</param>
    public virtual void AfterBlockBroken(SimState state, int owner, int target, int? breaker) { }
    /// <summary>
    /// Hook.ModifyPreBlockDamageTarget: who a damage to <paramref name="damage"/>'s Target hits instead, before its block (Wuppy's Loyalty), as this
    /// listener leaves <paramref name="targetSoFar"/> (Who.None: no one yet, the hook's null). Pure.
    /// </summary>
    public virtual int ModifyPreBlockDamageTarget(SimState state, int owner, DamageCtx damage, int targetSoFar, decimal amount) => targetSoFar;
    /// <summary>
    /// Hook.ModifyUnblockedDamageTarget: who takes what a damage got past its target's block (Die For You), as this listener leaves the target so far
    /// (<paramref name="damage"/>'s Target). Pure.
    /// </summary>
    public virtual int ModifyUnblockedDamageTarget(SimState state, int owner, DamageCtx damage, decimal amount) => damage.Target;
    /// <summary>
    /// PowerModel.ShouldPowerBeRemovedAfterOwnerDeath, the other way round: the power stays on <paramref name="owner"/> when it dies (a pet's Die For You
    /// and Wuppy's Loyalty), so a pet that dies keeps it listening (SimEngine.PetDied). Pure.
    /// </summary>
    public virtual bool StaysOnDeadOwner(SimState state, int owner) => false;

    /// <summary>
    /// Hook.ShouldPowerBeRemovedOnDeath: whether <paramref name="power"/>, on <paramref name="dying"/> as it dies, comes off (Creature.RemoveAllPowersAfterDeath
    /// asks every listener in the fight; one false keeps it: Illusion's). Pure.
    /// </summary>
    public virtual bool ShouldPowerBeRemovedOnDeath(SimState state, int owner, PowerId power, int dying) => true;
    /// <summary>
    /// Hook.ShouldCreatureBeRemovedFromCombatAfterDeath: whether <paramref name="creature"/>, dying, leaves the fight (false keeps it: a pet's own Die
    /// For You keeps Osty, dead, for a summon to revive). A dead enemy kept so isn't followed (SimEngine.AllyDeaths: unknown). Pure.
    /// </summary>
    public virtual bool ShouldCreatureBeRemovedFromCombatAfterDeath(SimState state, int owner, int creature) => true;
    /// <summary>
    /// Hook.ShouldStopCombatFromEnding: the fight goes on with no primary enemy alive (CombatManager.IsEnding: a death that brings creatures in), as
    /// SimEngine.FightEnding asks it. Pure.
    /// </summary>
    public virtual bool ShouldStopCombatFromEnding(SimState state, int owner) => false;
    /// <summary>
    /// Hook.ShouldClearBlock: whether <paramref name="creature"/>'s block is cleared as its side's turn starts (CombatManager.StartTurn; Barricade,
    /// Burrowed: no), as SimEngine.EnemyTurn asks it of each enemy. Pure.
    /// </summary>
    public virtual bool ShouldClearBlock(SimState state, int owner, int creature) => true;
    /// <summary>
    /// Hook.ShouldTakeExtraTurn's passes, Early then its own: whether <paramref name="player"/> takes another turn before the enemies act (Pael's Eye
    /// early; Extra Turn), as SimEngine.ExtraTurns asks it of each player once the players' turn is over (CombatManager.SwitchFromPlayerToEnemySide). Pure.
    /// </summary>
    public virtual bool ShouldTakeExtraTurnEarly(SimState state, int owner, int player) => false;
    public virtual bool ShouldTakeExtraTurn(SimState state, int owner, int player) => false;
    /// <summary>
    /// Its ShouldTakeExtraTurn answer asks what cards were played (Pael's Eye: none this turn), so in a projected turn, whose plays aren't known, it says
    /// nothing (SimEngine.TakeExtraTurns, decision #906).
    /// </summary>
    public virtual bool ExtraTurnAsksPlays => false;
    /// <summary>Hook.AfterTakingExtraTurn: the extra turn this listener gave <paramref name="player"/> begins (told to it alone; decision #906).</summary>
    public virtual IEnumerable<SimState> AfterTakingExtraTurn(SimState state, int owner, int player) => One(state);
    /// <summary>Hook.ShouldAllowHitting: whether <paramref name="creature"/> can be hit and receive powers (Creature.IsHittable, CanReceivePowers). Pure.</summary>
    public virtual bool ShouldAllowHitting(SimState state, int owner, int creature) => true;
    /// <summary>Hook.ShouldPlay: whether <paramref name="play"/>'s card, auto-played, plays (CardCmd.AutoPlay; SimEngine.ShouldPlay asks it: decision #475). Pure.</summary>
    public virtual bool ShouldPlay(SimState state, int owner, SimCardPlay play) => true;
    /// <summary>
    /// Hook.ShouldDraw: whether <paramref name="player"/> draws (CardPileCmd.DrawInternal asks every listener first, the turn's hand draw never one a
    /// simulation makes: SimEngine.DrawStopper, decision #702). Pure.
    /// </summary>
    public virtual bool ShouldDraw(SimState state, int owner, int player) => true;
    /// <summary>
    /// It stopped a draw (its ShouldDraw said no): the flash its ShouldDraw's code makes there (No Draw's), then Hook.AfterPreventingDraw, told to it alone
    /// (Fiddle's flash). Deterministic, on the state given.
    /// </summary>
    public virtual void AfterPreventingDraw(SimState state, int owner, int player) { }
    /// <summary>
    /// It kept <paramref name="creature"/>'s block as its side's turn started (its ShouldClearBlock said no first): Hook.AfterPreventingBlockClear, told to it
    /// alone (Blur's flash, Sturdy Clamp's block down to 10: SimEngine.KeepsBlock, decision #706). Deterministic, on the state given.
    /// </summary>
    public virtual void AfterPreventingBlockClear(SimState state, int owner, int creature) { }
    /// <summary>
    /// Hook.ShouldFlush: whether <paramref name="player"/>'s hand is flushed as their turn ends (CombatManager.FlushPlayerHand asks every listener, the first
    /// that says no keeping the whole hand: SimEngine.FlushHands, decision #707). Pure.
    /// </summary>
    public virtual bool ShouldFlush(SimState state, int owner, int player) => true;
    /// <summary>
    /// Hook.ShouldDie's late pass: whether <paramref name="creature"/>, a player at 0 HP, dies (CreatureCmd.Kill unless forced, every listener asked after
    /// Fairy in a Bottle's ShouldDie, the first that says no holding the death back: SimEngine.AtZero, decision #715; Lizard Tail's). Pure.
    /// </summary>
    public virtual bool ShouldDieLate(SimState state, int owner, int creature) => true;
    /// <summary>
    /// It held back <paramref name="creature"/>'s death (its ShouldDieLate said no): Hook.AfterPreventingDeath, told to it alone once the death is told
    /// (SimEngine.HeldBackDeaths, decision #715: Lizard Tail's use and heal from 0). Deterministic, on the state given.
    /// </summary>
    public virtual void AfterPreventingDeath(SimState state, int owner, int creature) { }
    /// <summary>The HP-loss pipeline (Hook.ModifyHpLost*): BeforeOsty, BeforeOstyLate, AfterOsty, AfterOstyLate.</summary>
    public virtual decimal ModifyHpLostBeforeOsty(SimState state, int owner, DamageCtx damage, decimal amount) => amount;
    public virtual decimal ModifyHpLostBeforeOstyLate(SimState state, int owner, DamageCtx damage, decimal amount) => amount;
    public virtual decimal ModifyHpLostAfterOsty(SimState state, int owner, DamageCtx damage, decimal amount) => amount;
    public virtual decimal ModifyHpLostAfterOstyLate(SimState state, int owner, DamageCtx damage, decimal amount) => amount;
    /// <summary>It changed an HP loss (the game's AfterModifyingHpLostBeforeOsty, or AfterOsty when <paramref name="afterOsty"/>): most flash.</summary>
    public virtual void AfterModifyingHpLost(SimState state, int owner, bool afterOsty) => state.LogFired(Name, amount: 0, owner);
    public virtual IEnumerable<SimState> BeforeAttack(SimState state, int owner, AttackInfo attack) => One(state);
    public virtual IEnumerable<SimState> AfterAttack(SimState state, int owner, AttackInfo attack) => One(state);
    public virtual IEnumerable<SimState> AfterBlockGained(SimState state, int owner, int gainer, int amount, SimCard? card) => One(state);
    /// <summary>A card event (one per card or star): draws, exhausts, discards, created cards, stars, shuffles. Player: who it happened to.</summary>
    public virtual IEnumerable<SimState> AfterCardEvent(SimState state, int owner, CardEvent cardEvent, int player) => One(state);
    /// <summary>
    /// Hook.AfterCardDrawn's first pass (AfterCardDrawnEarly): every listener's, before any listener's AfterCardDrawn (SimEngine.FireCardEvent), the card
    /// drawn SimState.DrawnCard. Player: who drew it.
    /// </summary>
    public virtual IEnumerable<SimState> AfterCardDrawnEarly(SimState state, int owner, int player) => One(state);
    // ---- end of a side's turn (Hook.BeforeSideTurnEnd: every listener's VeryEarly, then Early, then BeforeSideTurnEnd;
    // Hook.AfterSideTurnEnd: AfterSideTurnEnd, then Late): the players' as your turn ends, then the enemies' after their turn
    // (SimState.SideEnding). Every listener; the participants are SimState.EndsTheirTurn's.

    public virtual IEnumerable<SimState> BeforeSideTurnEndVeryEarly(SimState state, int owner) => One(state);
    public virtual IEnumerable<SimState> BeforeSideTurnEndEarly(SimState state, int owner) => One(state);
    public virtual IEnumerable<SimState> BeforeSideTurnEnd(SimState state, int owner) => One(state);
    public virtual IEnumerable<SimState> AfterSideTurnEnd(SimState state, int owner) => One(state);
    public virtual IEnumerable<SimState> AfterSideTurnEndLate(SimState state, int owner) => One(state);
    // ---- a side's turn start (Hook.BeforeSideTurnStart, then Hook.AfterSideTurnStart: AfterSideTurnStart, then Late): the enemies', its
    // participants the living enemies, and in a projection the players' next turn, its participants the living players and their pets
    // (CombatManager.StartTurn: CreaturesOnCurrentSide; SimState.SideStarting). Every listener.

    public virtual IEnumerable<SimState> BeforeSideTurnStart(SimState state, int owner) => One(state);
    public virtual IEnumerable<SimState> AfterSideTurnStart(SimState state, int owner) => One(state);
    public virtual IEnumerable<SimState> AfterSideTurnStartLate(SimState state, int owner) => One(state);
    /// <summary>
    /// Hook.AfterBlockCleared: <paramref name="creature"/>'s block was cleared as its side's turn started (CombatManager.StartTurn, after every
    /// creature of the side had its Creature.AfterTurnStart; told once for each of them, decision #567). Every listener.
    /// </summary>
    public virtual IEnumerable<SimState> AfterBlockCleared(SimState state, int owner, int creature) => One(state);
    // ---- a player's next turn's start in a projection (CombatManager.SetupPlayerTurn: decision #306): Hook.AfterEnergyReset (then Late),
    // Hook.BeforeHandDraw (then Late), Hook.AfterPlayerTurnStart (Early, its own, Late), each told the player whose turn it sets up. Every listener.

    public virtual IEnumerable<SimState> AfterEnergyReset(SimState state, int owner, int player) => One(state);
    public virtual IEnumerable<SimState> AfterEnergyResetLate(SimState state, int owner, int player) => One(state);
    public virtual IEnumerable<SimState> BeforeHandDraw(SimState state, int owner, int player) => One(state);
    public virtual IEnumerable<SimState> BeforeHandDrawLate(SimState state, int owner, int player) => One(state);
    public virtual IEnumerable<SimState> AfterPlayerTurnStartEarly(SimState state, int owner, int player) => One(state);
    public virtual IEnumerable<SimState> AfterPlayerTurnStart(SimState state, int owner, int player) => One(state);
    public virtual IEnumerable<SimState> AfterPlayerTurnStartLate(SimState state, int owner, int player) => One(state);
    /// <summary>
    /// Hook.AfterAutoPrePlayPhaseEntered: <paramref name="player"/>'s auto-pre-play phase as their next turn starts (CombatManager.RunAutoPrePlayPhase, after the
    /// side's turn-start hooks and the orbs' passives), run in a projection (decision #466). Every listener.
    /// </summary>
    public virtual IEnumerable<SimState> AfterAutoPrePlayPhaseEntered(SimState state, int owner, int player) => One(state);
    /// <summary>
    /// Hook.AfterAutoPostPlayPhaseEntered: <paramref name="player"/>'s auto-post-play phase as the players' turn ends (CombatManager.EndPlayerTurnPhaseOneInternal,
    /// before BeforeSideTurnEnd: SimEngine.AutoPostPlayOf), every listener for each player ending the turn (decision #553: Howl from Beyond's play of itself).
    /// </summary>
    public virtual IEnumerable<SimState> AfterAutoPostPlayPhaseEntered(SimState state, int owner, int player) => One(state);
    /// <summary>Hook.ModifySummonAmount: a summon's amount for <paramref name="summoner"/> as this listener leaves it (OstyCmd.Summon). Pure.</summary>
    public virtual decimal ModifySummonAmount(SimState state, int owner, int summoner, decimal amount) => amount;
    /// <summary>Hook.AfterSummon: <paramref name="summoner"/> summoned <paramref name="amount"/> (OstyCmd.Summon's last step).</summary>
    public virtual IEnumerable<SimState> AfterSummon(SimState state, int owner, int summoner, int amount) => One(state);
    /// <summary>Hook.AfterOstyRevived: <paramref name="player"/>'s dead Osty came back with a summon.</summary>
    public virtual IEnumerable<SimState> AfterOstyRevived(SimState state, int owner, int player) => One(state);
    /// <summary>A player tried a shot (AfterArrowShot: with or without an arrow): Covering Fire.</summary>
    public virtual IEnumerable<SimState> AfterArrowShot(SimState state, int owner, int shooter) => One(state);
    /// <summary>A shooter's arrow impaled an enemy (AfterArrowImpaled): Explosive Arrows.</summary>
    public virtual IEnumerable<SimState> AfterArrowImpaled(SimState state, int owner, int target, int shooter) => One(state);
    /// <summary>An orb was channeled for a player (AfterOrbChanneled): Metronome.</summary>
    public virtual IEnumerable<SimState> AfterOrbChanneled(SimState state, int owner, int player) => One(state);
    /// <summary>
    /// Hook.BeforePotionUsed: a potion has left its owner's belt and is about to act (PotionModel.OnUseWrapper, decision #313): Surrounded turns
    /// you to face its target.
    /// </summary>
    public virtual IEnumerable<SimState> BeforePotionUsed(SimState state, int owner, SimPotionUse use) => One(state);
    /// <summary>Hook.AfterPotionUsed: a potion acted and was logged (Reptile Trinket's Strength, Belt Buckle's Dexterity with none left).</summary>
    public virtual IEnumerable<SimState> AfterPotionUsed(SimState state, int owner, SimPotionUse use) => One(state);
    /// <summary>Hook.AfterPotionProcured: a potion joined <paramref name="player"/>'s belt (PotionCmd.TryToProcure: Alchemize's; Belt Buckle takes its Dexterity off).</summary>
    public virtual IEnumerable<SimState> AfterPotionProcured(SimState state, int owner, int player) => One(state);
    /// <summary>Hook.AfterGoldGained: <paramref name="player"/> gained gold (PlayerCmd.GainGold: Hand of Greed's kill; Dragon Fruit's max HP).</summary>
    public virtual IEnumerable<SimState> AfterGoldGained(SimState state, int owner, int player) => One(state);
    /// <summary>
    /// Hook.AfterCreatureAddedToCombat: a creature joined the fight mid-fight (CreatureCmd.Add, after its own set-up: SimEngine.Spawn), told to every
    /// listener (Philosopher's Stone's Strength on an enemy).
    /// </summary>
    public virtual IEnumerable<SimState> AfterCreatureAddedToCombat(SimState state, int owner, int creature) => One(state);
    /// <summary>Hook.ModifyOrbValue: an orb's value as this listener leaves it (Focus, Infused Core). Pure: reads the state, changes nothing.</summary>
    public virtual decimal ModifyOrbValue(SimState state, int owner, OrbCtx orb, decimal value) => value;
    /// <summary>Hook.ModifyOrbPassiveTriggerCount: how many times an orb's passive goes off (Gold-Plated Cables on the front orb). Pure.</summary>
    public virtual int ModifyOrbPassiveTriggerCounts(SimState state, int owner, OrbCtx orb, int count) => count;
    /// <summary>Hook.AfterModifyingOrbPassiveTriggerCount: this listener changed the count (a flash).</summary>
    public virtual void AfterModifyingOrbPassiveTriggerCount(SimState state, int owner, OrbCtx orb) { }
    /// <summary>Hook.AfterOrbEvoked: an orb was evoked, having acted on <see cref="SimState.OrbTargets"/> (Thunder).</summary>
    public virtual IEnumerable<SimState> AfterOrbEvoked(SimState state, int owner, OrbCtx orb) => One(state);
    /// <summary>A power landed on a creature (after Artifact): Sleight of Flesh, Vicious, Shroud.</summary>
    public virtual IEnumerable<SimState> AfterPowerApplied(SimState state, int owner, PowerId power, int amount, int applier, int target, bool debuff) => One(state);
    /// <summary>
    /// A creature died (AfterDeath; once per death): Crab Rage, Ravenous. <paramref name="removalPrevented"/>: its wasRemovalPrevented, true for a
    /// death something held back (Fairy in a Bottle, Lizard Tail: CreatureCmd.Kill tells it before the heal).
    /// </summary>
    public virtual void AfterDeath(SimState state, int owner, int dead, bool removalPrevented) { }

    /// <summary>A Doom kill killed these creatures (Hook.AfterDiedToDoom, once per kill, with the list it killed): Book Repair Knife.</summary>
    public virtual void AfterDiedToDoom(SimState state, int owner, IReadOnlyList<int> creatures) { }
    /// <summary>
    /// After this power was applied to its owner (the game's AfterApplied): Covered sets up Intercept on its applier. Once, when it
    /// lands on a creature without it; for an instanced power (<see cref="Instanced"/>) on every copy.
    /// </summary>
    public virtual void AfterApplied(SimState state, int owner, int applier, int amount) { }
    /// <summary>A new instance of this power is about to land on its owner (the game's BeforeApplied, after the amount's passes); told to it alone.</summary>
    public virtual void BeforeApplied(SimState state, int owner, int applier, int amount) { }
    /// <summary>
    /// A power is about to land on <paramref name="target"/> or change there (Hook.BeforePowerAmountChanged, PowerCmd.Apply and ModifyAmount, before the
    /// amount's passes), told to every listener: a new instance isn't on its target yet. <paramref name="powerTarget"/>: the power's own Target (what its
    /// IsVisible asks), as SimEngine.AmountReceived takes it: Who.None for none, null where it isn't known (a copy aimed at a teammate: decision #497).
    /// </summary>
    public virtual void BeforePowerAmountChanged(SimState state, int owner, PowerId power, int amount, int target, int applier, int? powerTarget = Who.None) { }
    /// <summary>
    /// This power came off <paramref name="owner"/> (PowerCmd.Remove: RemoveInternal, then PowerModel.AfterRemoved(oldOwner), told to it alone),
    /// with <paramref name="amount"/> the amount it had (RemoveInternal leaves it) and <paramref name="data"/> the Data it had (decision #454: its applier,
    /// DataCreature, where a read power keeps one; a copy's own). Deterministic, on the state given (SimEngine.RemovePower).
    /// </summary>
    public virtual void AfterRemoved(SimState state, int owner, int amount, int data) { }
    /// <summary>
    /// This power's copy aimed at <paramref name="aimedAt"/> came off <paramref name="owner"/> (decision #321: PowerCmd.Remove of that instance), with the
    /// amount it had: its AfterRemoved, for the copy whose Target that player is. A model that doesn't tell its copies apart hears it as AfterRemoved.
    /// </summary>
    public virtual void AfterAimedCopyRemoved(SimState state, int owner, int aimedAt, int amount)
    {
        if (Overrides(nameof(AfterRemoved))) AfterRemoved(state, owner, amount, data: 0);
    }
    /// <summary>After a block amount it changed was gained (the game's AfterModifyingBlockAmount): Pael's Legion, Vambrace, Stretch.</summary>
    public virtual void AfterModifyingBlockAmount(SimState state, int owner, int amount, SimCardPlay? play) { }
    /// <summary>After a damage amount it changed (the game's AfterModifyingDamageAmount): most only flash (FlashesOnDamageModified).</summary>
    public virtual void AfterModifyingDamageAmount(SimState state, int owner, SimCard? card) { if (FlashesOnDamageModified) state.LogFired(Name, amount: 0, owner); }

    // ---- a card play's own shape, decided once before its plays (CardModel.OnPlayWrapper: Hook.ModifyCardPlayResultLocation, then
    // GeneratePlayCount's Hook.ModifyCardPlayCount), each listener in turn on what the one before it gave

    /// <summary>
    /// Hook.ModifyCardPlayCount: how many times the card play plays (Echo Form). Asked once, before its first play, for a card play whose
    /// count the simulator decides (CardPlayAction.CountByModels); a model that changes it is told after (AfterModifyingCardPlayCount).
    /// </summary>
    public virtual int ModifyCardPlayCount(SimState state, int owner, SimCardPlay play, int count) => count;
    /// <summary>
    /// Hook.ModifyXValue (decision #489): the X of the card played, as this model's pass leaves the X it's given (<paramref name="xSoFar"/>: Chemical
    /// X's +2 on its owner's cards). Pure. The X a play's program uses is read live through the game's hook (ProgramEvaluator.XValue); the engine asks
    /// the passes only whether they change it (SimEngine.XPassesActed): a pass that does acts on that play.
    /// </summary>
    public virtual int ModifyXValue(SimState state, int owner, SimCardPlay play, int xSoFar) => xSoFar;
    /// <summary>
    /// Hook.AfterModifyingCardPlayCount, told a model whose ModifyCardPlayCount changed the count it was given (<paramref name="countBefore"/>): a model
    /// kept in copies tells only the copies whose own pass changed it (each copy is a listener of its own in the game).
    /// </summary>
    public virtual void AfterModifyingCardPlayCount(SimState state, int owner, SimCardPlay play, int countBefore) { }
    /// <summary>
    /// Hook.ModifyCardPlayResultLocation: where the card goes once its plays are over (Feral: back to your hand). Asked once, before its
    /// first play; a model that changes it is told after (AfterModifyingCardPlayResultLocation), still before the plays.
    /// </summary>
    public virtual SimResultLocation ModifyCardPlayResultLocation(SimState state, int owner, SimCardPlay play, SimResultLocation location) => location;
    public virtual void AfterModifyingCardPlayResultLocation(SimState state, int owner, SimCardPlay play, SimResultLocation location) { }
    /// <summary>The questions its game code asks of the fight's log (decision #191), as the history ledger counts them (held to the code: HistoryLedgerTests).</summary>
    public virtual IReadOnlyList<HistoryQuery> History => Array.Empty<HistoryQuery>();
}

/// <summary>
/// Where a played card goes once its plays are over, as Hook.ModifyCardPlayResultLocation leaves it: its usual pile (Default), the top of
/// its owner's hand (Feral), the top of their draw pile (Nostalgia, Rebound), the exhaust pile (the Exhaust keyword, Corruption's Skills),
/// nowhere (a Power, a copy made by a replay).
/// </summary>
public enum SimResultLocation { Default, HandTop, DrawTop, Exhaust, Nowhere }

/// <summary>The pile of a card whose cost is asked (card.Pile.Type): your hand, the play pile as it's played, or another.</summary>
public enum SimCardPile { Other, Hand, Play }

/// <summary>
/// A card whose energy cost the cost hooks are asked about (Hook.ModifyEnergyCostInCombat's card): its facts the hooks test (its type, keywords,
/// affliction), its owner and its pile.
/// </summary>
public readonly record struct SimCostedCard(SimCard Card, int Owner, SimCardPile Pile);

/// <summary>
/// A card's own hooks (its class's overrides of the game's hooks), listening from its owner's piles: the game lists every card in
/// every pile after its owner's relics, potions and orbs (CombatState.IterateHookListeners), so a card answers a hook after every
/// power and relic of its owner. One model per class (SimPlayer.Cards), named after the game's card class; each acts only on its own
/// cards' events (the card drawn, the cards in hand), as each copy's hook does in the game.
/// </summary>
public abstract class CardListener : SimModel
{
    public override bool ListensAsACard => true;
}

/// <summary>
/// The models the simulator knows, by the game's class name: the hand-written ones (a class of this assembly each) and the ones read from the
/// game's code (ReadModel, decision #195), which <see cref="Read"/> gives once: in the game the adapter reads them from the running game's
/// code on a worker as the mod loads (StartReading), in the simulator's tests they come from the file the catalog tests write, read on the first
/// ask. Made once and never changed after, so every search's thread shares them. A name not here isn't modelled.
/// </summary>
public static class SimModels
{
    /// <summary>
    /// Where the read models come from (set once, before any simulation: the tests' module initializers, read on the first ask; the game
    /// starts them on a worker instead: <see cref="StartReading"/>). Null: none.
    /// </summary>
    public static Func<IEnumerable<ModelSpec>>? Read { get; set; }

    /// <summary>Where every power class's rules come from (PowerRule: decision #234), set with <see cref="Read"/>. Null: none (no class can go below 0, none scales).</summary>
    public static Func<IEnumerable<PowerRule>>? ReadRules { get; set; }

    /// <summary>Where the turn's-end listeners the simulator doesn't follow come from (TurnEndGap: decision #303), set with <see cref="Read"/>. Null: none.</summary>
    public static Func<IEnumerable<TurnEndGap>>? ReadTurnEndGaps { get; set; }

    /// <summary>Where the listeners the players' next turn's start doesn't follow come from (TurnStartGap: decision #306), set with <see cref="Read"/>. Null: none.</summary>
    public static Func<IEnumerable<TurnStartGap>>? ReadTurnStartGaps { get; set; }

    /// <summary>
    /// Where what a projection's skipped commands can set off comes from (SkipListening: decision #867), set with <see cref="Read"/>. Null: nothing
    /// (no listener hears them).
    /// </summary>
    public static Func<SkipListening>? ReadSkipListening { get; set; }

    /// <summary>The read started on a worker (StartReading), or null: the models are read on the first ask, on its thread.</summary>
    private static volatile Task<LoadedModels>? _reading;

    /// <summary>
    /// Starts reading the models on a worker thread (the game, at the mod's load: reading every power's and relic's code takes a few tenths of
    /// a second, which the game's thread shouldn't spend). An ask before it's done waits for it (a search on a worker); the frame doesn't ask
    /// until it is (<see cref="Loaded"/>, SimWait.Models: a prediction is pending until then, never made without the models).
    /// </summary>
    /// <returns>The read, so the caller can say when it's done (the dev log's load times).</returns>
    public static Task StartReading(Func<IEnumerable<ModelSpec>> read, Func<IEnumerable<PowerRule>> readRules, Func<IEnumerable<TurnEndGap>>? readTurnEndGaps = null,
        Func<IEnumerable<TurnStartGap>>? readTurnStartGaps = null, Func<SkipListening>? readSkipListening = null)
    {
        Read = read;
        ReadRules = readRules;
        ReadTurnEndGaps = readTurnEndGaps;
        ReadTurnStartGaps = readTurnStartGaps;
        ReadSkipListening = readSkipListening;
        var reading = Task.Run(Load);
        _reading = reading;
        return reading;
    }

    /// <summary>How many models are known (hand-written and read), for the dev log's load times; waits for the read.</summary>
    public static int Count => ByName.Count;

    /// <summary>The models are read (or are read on the first ask, as in the tests): asking for one doesn't wait.</summary>
    public static bool Loaded => _reading?.IsCompleted ?? true;

    /// <summary>Waits up to <paramref name="milliseconds"/> for the models: true once they're read.</summary>
    public static bool WaitLoaded(int milliseconds)
    {
        var reading = _reading;
        if (reading == null || reading.IsCompleted) return true;
        if (milliseconds <= 0) return false;
        return SimJob.WaitAll(new[] { reading }, milliseconds); // a failed read is rethrown by the first ask; held by a Stopwatch (decision #582)
    }

    /// <summary>
    /// The models and the classes whose hooks couldn't be read, made once and never changed after (shared by every thread); the orbs' programs by
    /// their kind (an orb is never a listener: the engine runs its programs where OrbCmd and OrbQueue do).
    /// </summary>
    private sealed record LoadedModels(IReadOnlyDictionary<string, SimModel> ByName, IReadOnlyDictionary<string, string> Unread, IReadOnlyDictionary<OrbKind, ReadModel> Orbs,
        IReadOnlyDictionary<string, ReadModel> Enchantments, IReadOnlyDictionary<string, LoadedRule> Rules, IReadOnlyDictionary<string, TurnEndGap> TurnEndGaps,
        IReadOnlyDictionary<string, TurnStartGap> TurnStartGaps)
    {
        /// <summary>The monsters' own hooks read from their code (ModelKind.Monster, decision #427), by monster class: a listener of each enemy of that class.</summary>
        public IReadOnlyDictionary<string, ReadModel> Monsters { get; init; } = new Dictionary<string, ReadModel>();

        /// <summary>The monster classes whose hooks read whole at the reviewed builds and don't now, and why (their enemies' simulations are unknown).</summary>
        public IReadOnlyDictionary<string, string> MonstersUnread { get; init; } = new Dictionary<string, string>();

        /// <summary>The hooks a draw a projection leaves out sets off (SkipListening.DrawTells, decision #867).</summary>
        public IReadOnlyList<string> DrawTells { get; init; } = Array.Empty<string>();

        /// <summary>The listeners of each hook a projection's skipped command sets off, by the hook (SkipListening.Listeners, decision #867).</summary>
        public IReadOnlyDictionary<string, SkipListener[]> SkipListeners { get; init; } = new Dictionary<string, SkipListener[]>();
    }

    /// <summary>A power class's rules as the engine asks them (PowerRule), its scaling compiled once.</summary>
    private sealed record LoadedRule(bool AllowNegative, Func<SimState, int, decimal>? Scaled, string? Unread, bool Debuff, bool Counter, PowerVisibility Visibility, bool Temporary, PowerId? AppliesInside);

    private static readonly Lazy<LoadedModels> Models = new(() => _reading?.GetAwaiter().GetResult() ?? Load(), LazyThreadSafetyMode.ExecutionAndPublication);

    private static IReadOnlyDictionary<string, SimModel> ByName => Models.Value.ByName;

    private static readonly Lazy<Dictionary<string, SimModel>> HandWrittenByName = new(() =>
    {
        var byName = new Dictionary<string, SimModel>(StringComparer.Ordinal);
        foreach (var type in typeof(SimModel).Assembly.GetTypes())
        {
            if (type.IsAbstract || !typeof(SimModel).IsAssignableFrom(type) || type.GetConstructor(Type.EmptyTypes) == null) continue;
            var model = (SimModel)Activator.CreateInstance(type)!;
            byName[model.Name] = model;
        }
        return byName;
    }, LazyThreadSafetyMode.ExecutionAndPublication);

    /// <summary>
    /// Reads the models once: the hand-written ones and the read ones, with the classes whose hooks a game update made unreadable
    /// (ModelSpec.Unread) and why. Everything it makes is its own until it's published, and never changed after.
    /// </summary>
    private static LoadedModels Load()
    {
        var byName = new Dictionary<string, SimModel>(HandWrittenByName.Value, StringComparer.Ordinal);
        var unread = new Dictionary<string, string>(StringComparer.Ordinal);
        var orbs = new Dictionary<OrbKind, ReadModel>();
        var enchantments = new Dictionary<string, ReadModel>(StringComparer.Ordinal);
        var monsters = new Dictionary<string, ReadModel>(StringComparer.Ordinal);
        var monstersUnread = new Dictionary<string, string>(StringComparer.Ordinal);
        // A read model never stands in for a hand-written one: a class is one or the other (the reader skips a hand-written class: ReadModels).
        foreach (var spec in Read?.Invoke() ?? Enumerable.Empty<ModelSpec>())
        {
            // A monster's own hooks (decision #427): kept apart from the powers and relics by name, a listener of its enemies.
            if (spec.Kind == ModelKind.Monster)
            {
                if (spec.Unread != null) { monstersUnread[spec.Name] = spec.Unread; continue; }
                try { monsters[spec.Name] = new ReadModel(spec); }
                catch (InvalidOperationException exception) { monstersUnread[spec.Name] = $"{spec.Name}'s hooks couldn't be compiled ({exception.Message}): what it does isn't simulated"; }
                continue;
            }
            if (byName.ContainsKey(spec.Name)) continue;
            if (spec.Unread != null) { unread[spec.Name] = spec.Unread; continue; }
            if (spec.Kind == ModelKind.Orb)
            {
                try { if (spec.Orb is { } kind) orbs[kind] = new ReadModel(spec); }
                catch (InvalidOperationException exception) { unread[spec.Name] = $"{spec.Name}'s code couldn't be compiled ({exception.Message}): what it does isn't simulated"; }
                continue;
            }
            // An affliction (decision #225): a fact of its card, nothing to run; only an unread one (above) changes a simulation.
            if (spec.Kind == ModelKind.Affliction) continue;
            // An enchantment (decision #217): its programs run where its card plays, never as a listener.
            if (spec.Kind == ModelKind.Enchantment)
            {
                try { enchantments[spec.Name] = new ReadModel(spec); }
                catch (InvalidOperationException exception) { unread[spec.Name] = $"{spec.Name}'s code couldn't be compiled ({exception.Message}): what it does isn't simulated"; }
                continue;
            }
            // A program the simulator can't compile (a command on a creature its engine functions don't name) is the class unread, never a
            // failure of every model (decision #92).
            try { byName.Add(spec.Name, new ReadModel(spec)); }
            catch (InvalidOperationException exception) { unread[spec.Name] = $"{spec.Name}'s hooks couldn't be compiled ({exception.Message}): what it does isn't simulated"; }
        }
        var rules = new Dictionary<string, LoadedRule>(StringComparer.Ordinal);
        foreach (var rule in ReadRules?.Invoke() ?? Enumerable.Empty<PowerRule>())
        {
            Func<SimState, int, decimal>? scaled = null;
            var unreadRule = rule.Unread;
            try { if (rule.ScaledForPlayers is { } value) scaled = ReadModel.CompileScaling(rule.Name, value); }
            catch (InvalidOperationException exception) { unreadRule = $"{rule.Name}'s scaling for the players couldn't be compiled ({exception.Message})"; }
            rules[rule.Name] = new LoadedRule(rule.AllowNegative, scaled, unreadRule, rule.Debuff, rule.Counter, rule.Visibility, rule.Temporary,
                rule.AppliesInside is { } inside ? new PowerId(inside) : null);
        }
        var turnEndGaps = new Dictionary<string, TurnEndGap>(StringComparer.Ordinal);
        foreach (var gap in ReadTurnEndGaps?.Invoke() ?? Enumerable.Empty<TurnEndGap>())
            if (!byName.ContainsKey(gap.Name) && (gap.ActsForAnEnemy || gap.ActsForAPlayer)) turnEndGaps[gap.Name] = gap;
        // A hand-written model may leave a turn's-start hook of its class unanswered (decision #306): its gap stays; a read one runs itself there.
        var turnStartGaps = new Dictionary<string, TurnStartGap>(StringComparer.Ordinal);
        foreach (var gap in ReadTurnStartGaps?.Invoke() ?? Enumerable.Empty<TurnStartGap>())
            if ((!byName.ContainsKey(gap.Name) || IsHandWritten(gap.Name)) && (gap.ActsForAnEnemy || gap.ActsForAPlayer)) turnStartGaps[gap.Name] = gap;
        var listening = ReadSkipListening?.Invoke() ?? SkipListening.None;
        var skipListeners = listening.Listeners.GroupBy(listener => listener.Hook, StringComparer.Ordinal).ToDictionary(group => group.Key, group => group.ToArray(), StringComparer.Ordinal);
        return new LoadedModels(byName, unread, orbs, enchantments, rules, turnEndGaps, turnStartGaps)
        {
            Monsters = monsters, MonstersUnread = monstersUnread, DrawTells = listening.DrawTells, SkipListeners = skipListeners,
        };
    }

    /// <summary>The power can go below 0 (PowerModel.AllowNegative, read from its code: decision #234): ShouldRemoveDueToAmount takes it at exactly 0.</summary>
    public static bool AllowsNegative(PowerId power) => Models.Value.Rules.GetValueOrDefault(power.Name)?.AllowNegative == true;

    /// <summary>The power's class is a debuff (PowerModel.Type, read from its code), whatever its amount: what PowerCmd.Apply's tick skip tests.</summary>
    public static bool IsDebuffClass(PowerId power) => Models.Value.Rules.GetValueOrDefault(power.Name)?.Debuff == true;

    /// <summary>The power's class is a temporary power (ITemporaryPower, read from its interfaces: PowerRule.Temporary, decision #668).</summary>
    public static bool IsTemporary(PowerId power) => Models.Value.Rules.GetValueOrDefault(power.Name)?.Temporary == true;

    /// <summary>
    /// A temporary power's stat (its InternallyAppliedPower, the class its BeforeApplied lands: PowerRule.AppliesInside, decision #672): Strength for
    /// Piercing Wail's; null for any other power, or a temporary one whose stat isn't read.
    /// </summary>
    public static PowerId? AppliesInside(PowerId power) => Models.Value.Rules.GetValueOrDefault(power.Name)?.AppliesInside;

    /// <summary>
    /// The power at <paramref name="amount"/> is a debuff (PowerModel.GetTypeForAmount, its Type, StackType and AllowNegative read from its code:
    /// decision #293): a counter that can go below 0 is one below 0 (Strength -2); a debuff that can't is a buff below 0; any other is its Type.
    /// </summary>
    public static bool IsDebuffAt(PowerId power, int amount)
    {
        var rule = Models.Value.Rules.GetValueOrDefault(power.Name);
        if (rule == null) return false;
        if (rule.Counter && rule.AllowNegative && amount < 0) return true;
        if (!rule.AllowNegative && rule.Debuff && amount < 0) return false;
        return rule.Debuff;
    }

    /// <summary>
    /// The power landing is shown (PowerModel.IsVisible, decision #331): with a Target that's a player other than you, no; else its class's
    /// IsVisibleInternal (PowerRule.Visibility, read from its code): shown, hidden, or shown when you applied it. Where its Target or its class's
    /// getter isn't known, the state is unknown (SimState.Unmodelled) and it counts as shown.
    /// </summary>
    public static bool IsVisible(SimState state, PowerId power, int applier, int? powerTarget)
    {
        if (powerTarget is not { } aimedAt) state.Unmodelled ??= $"whether {power.Name} is shown (PowerModel.IsVisible: its Target) isn't known for a copy aimed at a teammate";
        else if (aimedAt != Who.None && aimedAt != Who.You && !Who.IsEnemy(aimedAt)) return false;
        switch (Models.Value.Rules.GetValueOrDefault(power.Name)?.Visibility ?? PowerVisibility.Shown)
        {
            case PowerVisibility.Hidden: return false;
            case PowerVisibility.ShownWhenYouApplied: return applier == Who.You;
            case PowerVisibility.NotRead:
                state.Unmodelled ??= $"whether {power.Name} is shown (its IsVisibleInternal) couldn't be read from the game's code";
                return true;
            default: return true;
        }
    }

    /// <summary>
    /// A new <paramref name="power"/> on an enemy as PowerCmd.Apply lands it in a fight of more than one player: <paramref name="amount"/> scaled by its
    /// class's GetScaledAmountForMultiplayer (read from its code when its ShouldScaleInMultiplayer is true: decision #234), whole (ApplyInternal's
    /// cast). Unscaled for one that isn't; one whose scaling couldn't be read makes the simulation unknown.
    /// </summary>
    public static int ScaledForPlayers(SimState state, PowerId power, int amount)
    {
        var rule = Models.Value.Rules.GetValueOrDefault(power.Name);
        if (rule == null) return amount;
        if (rule.Unread is { } why) { state.Unmodelled ??= why; return amount; }
        return rule.Scaled is { } scaled ? (int)scaled(state, amount) : amount;
    }

    /// <summary>An enchantment's programs read from its class's code (ModelKind.Enchantment), or null: none to run, or not read (UnreadReason).</summary>
    public static ReadModel? Enchantment(string name) => Models.Value.Enchantments.GetValueOrDefault(name);

    /// <summary>
    /// The model a name in a player's piles' listeners stands for (SimPlayer.Cards): a card class's, or an enchantment's that listens from its card's place
    /// (decision #725: ReadModel.ListensAsAnEnchantment, Slither's); null for neither.
    /// </summary>
    public static SimModel? CardListener(string name) =>
        ByName.GetValueOrDefault(name) ?? (Models.Value.Enchantments.GetValueOrDefault(name) is { ListensAsAnEnchantment: true } enchantment ? enchantment : null);

    /// <summary>An orb kind's programs read from its class's code (ModelKind.Orb), or null: not read (an unread class: <see cref="OrbUnreadReason"/>).</summary>
    public static ReadModel? Orb(OrbKind kind) => Models.Value.Orbs.GetValueOrDefault(kind);

    /// <summary>Why an orb kind's class couldn't be read (its class's name: the kind and "Orb"), or a reason the orb isn't simulated.</summary>
    public static string OrbUnreadReason(OrbKind kind) =>
        UnreadReason(kind + "Orb") ?? $"{kind}Orb's code isn't read: what it does isn't simulated";

    /// <summary>The class has a hand-written model (Sim/Models): it keeps it until a parity proof converts it (decision #195), so it isn't read.</summary>
    public static bool IsHandWritten(string name) => HandWrittenByName.Value.ContainsKey(name);

    /// <summary>The hand-written model of a class, or null (made without reading the game's code: safe while the read models load).</summary>
    public static SimModel? HandWritten(string name) => HandWrittenByName.Value.GetValueOrDefault(name);

    /// <summary>The hand-written models' names (Sim/Models), each a game class's or one of the simulator's own.</summary>
    public static IEnumerable<string> HandWrittenNames => HandWrittenByName.Value.Keys;

    /// <summary>
    /// Why a class's hooks couldn't be read, when they read whole at the reviewed builds and don't now (a game update): a simulation it's in
    /// is unknown (SimState.Unmodelled), never exact without it (decision #92). Null: read, hand-written, or never modelled.
    /// </summary>
    public static string? UnreadReason(string name) => Models.Value.Unread.GetValueOrDefault(name);

    /// <summary>
    /// Why the class, owned by an enemy (<paramref name="enemyOwner"/>) or a player, acts as the enemies' side's turn ends where the simulator doesn't
    /// follow it (TurnEndGap, decision #303): the state after that turn's end is unknown. Null: modelled, or it never acts there, or, in a
    /// projection (<paramref name="forecasting"/>), what it does there changes nothing a projection follows (TurnEndGap.ForecastIgnores, decision #308).
    /// </summary>
    public static string? TheirTurnEndGap(string name, bool enemyOwner, bool forecasting = false) =>
        Models.Value.TurnEndGaps.GetValueOrDefault(name) is { } gap && (enemyOwner ? gap.ActsForAnEnemy : gap.ActsForAPlayer) && !(forecasting && gap.ForecastIgnores) ? gap.Why : null;

    /// <summary>
    /// Why the class, owned by an enemy (<paramref name="enemyOwner"/>) or a player, acts as the players' next turn starts where a projection doesn't
    /// follow it (TurnStartGap, decision #306): the state after that turn's start is unknown. Null: modelled there, or it never acts there, or what it
    /// does there changes nothing a projection follows (TurnStartGap.ForecastIgnores, decision #308: only a projection runs a turn's start).
    /// </summary>
    public static string? YourTurnStartGap(string name, bool enemyOwner) =>
        Models.Value.TurnStartGaps.GetValueOrDefault(name) is { } gap && (enemyOwner ? gap.ActsForAnEnemy : gap.ActsForAPlayer) && !gap.ForecastIgnores ? gap.Why : null;

    /// <summary>The hooks a draw a projection leaves out sets off (decision #867: the players' hand's draw as their turn starts, and any draw then).</summary>
    public static IReadOnlyList<string> DrawTells => Models.Value.DrawTells;

    /// <summary>The listeners of <paramref name="hook"/> as a command a projection goes past sets it off (decision #867); none when no class answers it so.</summary>
    public static SkipListener[] SkipListenersOf(string hook) => Models.Value.SkipListeners.GetValueOrDefault(hook) ?? Array.Empty<SkipListener>();

    /// <summary>
    /// The class's turn's-end gap where a projection goes past it (TurnEndGap.ForecastIgnores, decision #308): it acts for an owner of that kind as the
    /// enemies' side's turn ends, and what its commands set off (its Tells) a listener may hear (decision #867). Null otherwise.
    /// </summary>
    public static TurnEndGap? TheirTurnEndSkipped(string name, bool enemyOwner) =>
        Models.Value.TurnEndGaps.GetValueOrDefault(name) is { ForecastIgnores: true } gap && (enemyOwner ? gap.ActsForAnEnemy : gap.ActsForAPlayer) ? gap : null;

    /// <summary>The class's turn's-start gap where a projection goes past it (TurnStartGap.ForecastIgnores), as <see cref="TheirTurnEndSkipped"/>.</summary>
    public static TurnStartGap? YourTurnStartSkipped(string name, bool enemyOwner) =>
        Models.Value.TurnStartGaps.GetValueOrDefault(name) is { ForecastIgnores: true } gap && (enemyOwner ? gap.ActsForAnEnemy : gap.ActsForAPlayer) ? gap : null;

    /// <summary>A monster class's own hooks read from its code (decision #427), or null: none it runs, or not read (MonsterUnreadReason).</summary>
    public static ReadModel? Monster(string monster) => monster.Length == 0 ? null : Models.Value.Monsters.GetValueOrDefault(monster);

    /// <summary>Why a monster class's hooks, read whole at the reviewed builds, couldn't be read now (a game update): its enemies' simulations are unknown.</summary>
    public static string? MonsterUnreadReason(string monster) => Models.Value.MonstersUnread.GetValueOrDefault(monster);

    public static SimModel? Get(string name) => ByName.GetValueOrDefault(name);

    public static bool Has(string name) => ByName.ContainsKey(name);

    /// <summary>The model decides a card play's count itself (it overrides ModifyCardPlayCount: Echo Form): the adapter leaves its part out (CardPlays.ModelledReplays).</summary>
    public static bool DecidesPlayCount(string name) => Get(name) is { } model && model.Overrides(nameof(SimModel.ModifyCardPlayCount));

    public static IEnumerable<string> Names => ByName.Keys;
}
