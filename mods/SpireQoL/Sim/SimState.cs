using System.Collections.Frozen;
using System.Collections.Immutable;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SpireQoL.Sim;

/// <summary>
/// Where the running game is main's build and main's code does a rule differently from beta's (decision #169: the adapter tells it from
/// the game's code, SimAdapter.BranchRules): the simulator follows main's way for each flag set. None (the default): beta's, every rule.
/// </summary>
[Flags]
public enum MainRule
{
    None = 0,
    /// <summary>Omnislice's splash is unpowered (Unpowered | Move) through every damage modifier, and Thorns answers it (beta: a powered hit, caps only).</summary>
    SplashIsUnpowered = 2,
    /// <summary>
    /// CreatureCmd.Damage works out what the damage does as it applies it, each HP-loss change told as it's made, and lists Osty's result before
    /// his player's (beta: the results are worked out first, CreatureCmd.GetDamageResults, then applied with the changes told: ApplyDamageResults;
    /// from v0.115.0 after Hook.BeforeDamageReceived, as main, where v0.114.0 worked them out before it).
    /// </summary>
    HpLossToldAsMade = 8,
    /// <summary>
    /// A debuff new on a creature of the players' side skips its next duration tick whenever it lands (PowerCmd.Apply sets SkipNextDurationTick on
    /// any side's turn; beta, v0.114.0: only during the enemies' turn, CombatState.CurrentSide == CombatSide.Enemy).
    /// </summary>
    DebuffSkipsTickOnAnyTurn = 16,
    /// <summary>
    /// A creature's powers go as it dies, during its own move too (CreatureCmd.Kill's RemoveAllPowersAfterDeath; beta, v0.114.0: an enemy killed
    /// while its move runs keeps them, and the rest of its move's hooks are told to them, until MonsterModel.PerformMove takes them off at its end;
    /// a player killed during their own attack keeps them and their hooks until AttackCommand.Execute puts them out at its end).
    /// </summary>
    PowersGoAtDeath = 32,
}

/// <summary>A side of the fight whose turn is ending (SimState.SideEnding): none, the players' or the enemies'.</summary>
public enum TurnSide { None, Players, Enemies }

/// <summary>
/// The phase of a player's turn (the game's PlayerTurnPhase, by its numbers: HookFact.TurnPhase, decision #436), as SimEngine.TurnPhaseOf tells it;
/// TurnPhaseTests holds it to the game's on both branches.
/// </summary>
public enum SimTurnPhase { None, Start, AutoPrePlay, Play, AutoPostPlay, End }

/// <summary>
/// Plain combat state for the outcome simulator: no game types, so the simulator can be tested on
/// its own (tests/SpireQoL.Sim.Tests). SimAdapter builds it from the live game.
/// Amounts are already through the game's modifiers where the game would apply them (damage per
/// enemy is precomputed per target; block amounts are what you'd gain).
/// </summary>
public enum OrbKind
{
    Lightning, Frost, Dark, Glass, Plasma,
    /// <summary>An orb on the board the simulator doesn't know (another mod's): it does nothing here, and the audit matches any orb.</summary>
    Unknown,
    /// <summary>
    /// A random orb to channel (OrbModel.GetRandomOrb: Chaos, The Magician, Trash to Treasure): channelling it is a branch per
    /// orb it can be (SimEngine.RandomOrbs), so no orb on the board is ever Random.
    /// </summary>
    Random,
}

/// <summary>
/// An orb in a player's slots, as its class's code keeps it (decision #214): its kind, its own fields (GlassOrb's _passiveVal, the number its passive
/// lowers), and its values as the game shows them (its PassiveVal and EvokeVal getters through Hook.ModifyOrbValue: the adapter reads them, and the
/// engine works them out again from the getters' code, ModelSpec.OrbValues, when an orb is channelled and whenever what they read changes). A value
/// whose getter is one of its fields (DarkOrb's EvokeVal is _evokeVal) is kept only as the value.
/// </summary>
public sealed class SimOrb
{
    public OrbKind Kind;
    /// <summary>Its PassiveVal as the game shows it now.</summary>
    public int Passive;
    /// <summary>Its EvokeVal as the game shows it now.</summary>
    public int Evoke;
    /// <summary>Its own fields its code reads and stores (GlassOrb's _passiveVal), but a value's own (ModelSpec.OrbAliases).</summary>
    public NamedCounts Fields = NamedCounts.Empty;

    public SimOrb Clone() => (SimOrb)MemberwiseClone();

    /// <summary>For branch keys (SimState.Key): every number of the orb.</summary>
    internal void Hash(ref BranchKey key)
    {
        key.Add((int)Kind); key.Add(Passive); key.Add(Evoke); Fields.Hash(ref key);
    }
}

/// <summary>
/// An enemy in a state. Copies of a state inside a run share their enemies (decision #545: SimState.Copy), each one copied for a state only as that
/// state changes it (SimState.MutableEnemy), so every change to an enemy goes through MutableEnemy, never through a reference read elsewhere. In the
/// Debug build a change to a shared enemy fails as it's made (Written), and so does a read of one a state copied in its place under the test switch
/// (SimState.GuardBranches: Retire), but of what never changes during a run (its id, name, monster, rules, spawns and the like: a stale reference
/// reads them right).
/// </summary>
public sealed class SimEnemy
{
    /// <summary>
    /// Held by more than one copy of a state (SimState.Copy inside a run: decision #545), so it isn't changed while it is: a state that changes it puts a
    /// copy of its own in its place first (SimState.MutableEnemy).
    /// </summary>
    internal bool Shared => _alsoHeldBy > 0;

    /// <summary>
    /// How many states hold it besides one (decision #546): one more for each copy of a state holding it (Share), one fewer as one of them puts a copy of
    /// its own in its place (Released), so the last state holding it changes it in place. A state dropped (merged, cut, spent) never says so: the count
    /// can only be too high, and too high costs a copy, never a change reaching another state. A run's states are its thread's alone (decision #107).
    /// </summary>
    private int _alsoHeldBy;

#if DEBUG
    /// <summary>
    /// A state put a copy in its place while it was the state's own (SimState.MutableEnemy under the test switch, GuardBranches): a reference to it is
    /// one read before the change, so reading or changing it fails.
    /// </summary>
    private bool _retired;

    private T Read<T>(T value) => _retired ? throw new InvalidOperationException(RetiredUse) : value;

    private T Written<T>(T value)
    {
        if (_retired) throw new InvalidOperationException(RetiredUse);
        _keptKey = 0;
        if (Shared) throw new InvalidOperationException("an enemy shared between copies of a state was changed: a change goes through SimState.MutableEnemy, which copies it for its state first");
        return value;
    }

    private const string RetiredUse = "an enemy was read or changed through a reference taken before its state put a copy in its place (SimState.MutableEnemy): take it again from the state";

    /// <summary>Marks it retired (the test switch's: SimState.MutableEnemy put a copy of the state's own enemy in its place).</summary>
    internal void Retire() => _retired = true;
#else
    private static T Read<T>(T value) => value;

    private T Written<T>(T value)
    {
        _keptKey = 0;
        return value;
    }
#endif

    /// <summary>
    /// What the listener cache checks it by (ListenerStamps): a new number whenever its powers get other names, it dies or comes back, or its id or
    /// monster changes. Its copies keep it.
    /// </summary>
    internal long ListenerStamp = ListenerStamps.Next();

    /// <summary>A field it listens by, changed: a new stamp when <paramref name="changes"/> (what it listens with is different).</summary>
    private T Listened<T>(bool changes, T value)
    {
        if (changes) ListenerStamp = ListenerStamps.Next();
        return value;
    }

    /// <summary>A copy of a state holds it too (SimState.Copy).</summary>
    internal void Share() => _alsoHeldBy++;

    /// <summary>A state that held it put a copy of its own in its place (SimState.MutableEnemyAt).</summary>
    internal void Released() => _alsoHeldBy--;

    public int Id { get => _id; set => _id = Listened(_id != value, Written(value)); }
    private int _id;
    public string Name { get => _name; set => _name = Written(value); }
    private string _name = "";
    /// <summary>
    /// Its monster's class (MonsterModel's: "BowlbugRock"), as a power's code tests it (base.Owner.Monster is BowlbugRock); "" for none read (a
    /// test's enemy), which is no class a power's code names.
    /// </summary>
    public string Monster { get => _monster; set => _monster = Listened(_monster != value, Written(value)); }
    private string _monster = "";
    public int Hp { get => Read(_hp); set => _hp = Listened(_hp > 0 != value > 0, Written(value)); }
    private int _hp;
    public int Block { get => Read(_block); set => _block = Written(value); }
    private int _block;
    /// <summary>Can be targeted and hit (alive and hittable when the simulation starts).</summary>
    public bool Hittable { get => _hittable; set => _hittable = Written(value); }
    private bool _hittable = true;
    /// <summary>
    /// Its HP bar shows infinite HP (Creature.HpDisplay.IsInfinite(): Hardened Shell's once its budget is spent, Waterfall Giant's about to blow), read
    /// by the adapter and set by the code that sets it (HpShownStep, decision #718): Hellraiser's cap on endless auto-plays reads it.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool HpShownInfinite { get => Read(_hpShownInfinite); set => _hpShownInfinite = Written(value); }
    private bool _hpShownInfinite;
    /// <summary>
    /// Its death sets off Fatal: every power on it answers ShouldOwnerDeathTriggerFatal true (PowerModel's; Minion's says no), read by the adapter from
    /// its powers' code as the simulation starts (Book Repair Knife's count of the Doom kills). Null where one's answer couldn't be read (Reattach's:
    /// whether its other segments are dead).
    /// </summary>
    public bool? DeathSetsOffFatal { get => _deathSetsOffFatal; set => _deathSetsOffFatal = Written(value); }
    private bool? _deathSetsOffFatal = true;
    /// <summary>
    /// The game's preview of its next poison tick as the board was read (PoisonPower.CalculateTotalDamageNextTurn), what the play check holds the
    /// simulator's own (SimEngine.PoisonPreview, worked out from the state by Poison's code: decision #562) to. The simulator never changes it.
    /// </summary>
    public int Poison { get => _poison; set => _poison = Written(value); }
    private int _poison;
    /// <summary>Barricade, its power: whether its block is kept between turns is its ShouldClearBlock's, read from its code (SimEngine.KeepsBlock).</summary>
    [JsonIgnore] public bool Barricade { get => Powers.Has(PowerId.Barricade); set => Set(PowerId.Barricade, value ? 1 : 0); }
    public bool Stunned { get => Read(_stunned); set => _stunned = Written(value); }
    private bool _stunned;
    /// <summary>
    /// Its next move is an attack (MonsterModel.IntendsToAttack: an Attack or Death Blow intent), read from the game; a stun replaces the move
    /// (CreatureCmd.Stun sets the STUNNED move), so it doesn't attack once Stunned (Go for the Eyes' test).
    /// </summary>
    public bool IntendsToAttack { get => Read(_intendsToAttack); set => _intendsToAttack = Written(value); }
    private bool _intendsToAttack;
    /// <summary>Its attack this turn: damage of each hit on you (the intent's numbers).</summary>
    public List<int> Hits { get => Read(_hits); set => _hits = Written(value); }
    private List<int> _hits = new();
    /// <summary>
    /// Its attack as pipeline inputs (docs/SIMULATOR.md): each hit's base and the captured terms of unmodelled sources on each
    /// player, so Weak, Strength and the rest are applied as the hit lands. Null: Hits holds the final numbers.
    /// </summary>
    public List<IntentHit>? Intent { get => Read(_intent); set => _intent = Written(value); }
    private List<IntentHit>? _intent;
    /// <summary>
    /// Its move this turn as its code runs it (decision #195: the move's program, read by the adapter), in order: its attack (MoveAttackAction:
    /// the intent's hits), the powers it applies (MovePowerAction) and the block it gives (MoveBlockAction), so what it does before a later hit
    /// (Vulnerable on you, Strength to an ally) changes that hit. Null: its intent's hits alone (a move not read whole). Fixed during a run.
    /// </summary>
    public IReadOnlyList<SimAction>? Move { get => Read(_move); set => _move = Written(value); }
    private IReadOnlyList<SimAction>? _move;
    /// <summary>Block its side's moves gave it this enemy turn (MoveBlockAction), on top of what it kept from before (Barricade).</summary>
    public int MoveBlock { get => Read(_moveBlock); set => _moveBlock = Written(value); }
    private int _moveBlock;
    /// <summary>
    /// The creatures its death adds to the fight (Surprise: the Gremlin Merc's Sneaky and Fat Gremlin; Infested's Wrigglers; Stock's next Axebot), in
    /// the order the game adds them, each by the power that adds it: SimEngine.Spawn. Null: none read (a state written without them: a test's, an older
    /// report's), so a death adds none, or for one that joined in the simulation is unknown (decision #554); the adapter lists every creature a power's
    /// code adds, or why it couldn't (SimSpawn.Unread), and one that joins has its SimSpawn.Spawns (decision #555).
    /// </summary>
    public List<SimSpawn>? Spawns { get => _spawns; set => _spawns = Written(value); }
    private List<SimSpawn>? _spawns;
    /// <summary>
    /// The moves its powers' code can set it to (SetMoveStep: Steam Eruption's AboutToBlowState), by the monster's property holding each, read by the
    /// adapter from its monster (null for one it couldn't read: setting it is unknown). Null: none read (a state written without them), so its move
    /// stays the one its intent shows. Fixed during a run.
    /// </summary>
    public Dictionary<string, SimMove?>? SetMoves { get => _setMoves; set => _setMoves = Written(value); }
    private Dictionary<string, SimMove?>? _setMoves;
    /// <summary>
    /// The enemy whose death (SimEngine.Spawn) or move (SimEngine.MoveSpawn) added it to the fight during the simulation; null for one there from the start.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? AddedBy { get => _addedBy; set => _addedBy = Written(value); }
    private int? _addedBy;
    /// <summary>
    /// It died during the simulation and its code brought it back (Steam Eruption's TriggerAboutToBlowState: SetHpStep on its dead owner): the play
    /// killed it (its death was told), and it's in the fight again.
    /// </summary>
    public bool Revived { get => Read(_revived); set => _revived = Written(value); }
    private bool _revived;
    /// <summary>
    /// It died before the enemies' moves began (your turn, your end of turn, the enemies' turn start) and its own death's code brought it straight
    /// back (the Waterfall Giant): it died before acting all the same, as the Death Skull says (decision #295), though it's alive when it would act.
    /// </summary>
    public bool RevivedBeforeActing { get => Read(_revivedBeforeActing); set => _revivedBeforeActing = Written(value); }
    private bool _revivedBeforeActing;
    /// <summary>
    /// Each hit's amount on teammate k (their own Vulnerable, Intangible, Tank...: the game's damage math per
    /// target); missing: the same as yours.
    /// </summary>
    public List<List<int>> TeammateHits { get => Read(_teammateHits); set => _teammateHits = Written(value); }
    private List<List<int>> _teammateHits = new();

    // ---- per-branch results
    /// <summary>Damage instances that got through its block during your turn (incl. end of turn).</summary>
    public int UnblockedInstances { get => Read(_unblockedInstances); set => _unblockedInstances = Written(value); }
    private int _unblockedInstances;
    /// <summary>Dead before it could act (your turn, your end of turn, or its poison tick).</summary>
    public bool DiedBeforeActing { get => Read(_diedBeforeActing); set => _diedBeforeActing = Written(value); }
    private bool _diedBeforeActing;

    /// <summary>
    /// Its Poison's stacks: the power (PoisonPower, read from its code: it ticks as the enemies' turn starts), in its place among its powers.
    /// Poison above is the game's preview of their next tick as read; the simulator's is SimEngine.PoisonPreview.
    /// </summary>
    [JsonIgnore] public int PoisonStacks { get => Powers[PowerId.Poison]; set => Set(PowerId.Poison, value); }

    // Reactions to your card plays (block it gains during your turn; decompile v0.111.0).
    /// <summary>Curl Up: block it gains after a card whose attack damaged it (once; the power goes).</summary>
    [JsonIgnore] public int CurlUp { get => Powers[PowerId.CurlUp]; set => Set(PowerId.CurlUp, value); }
    /// <summary>Sneaky: block it gains after each Attack you play.</summary>
    [JsonIgnore] public int Sneaky { get => Powers[PowerId.Sneaky]; set => Set(PowerId.Sneaky, value); }
    /// <summary>Skittish: block it gains after a card's attack gets damage through its block (once per turn; 0 once used).</summary>
    [JsonIgnore] public int Skittish { get => Powers[PowerId.Skittish]; set => Set(PowerId.Skittish, value); }
    // Being hit (decompile v0.111.0):
    /// <summary>
    /// Thorns: damage to you (blockable) before each hit of your card's attack on it
    /// (ThornsPower.BeforeDamageReceived on powered attacks), after the game's damage math (0 = none).
    /// </summary>
    [JsonIgnore] public int Thorns { get => Powers[PowerId.Thorns]; set => Set(PowerId.Thorns, value); }
    /// <summary>Burrowed: keeps its block between turns; breaking that block stuns it (AfterBlockBroken), and the power and its block go.</summary>
    [JsonIgnore] public bool Burrowed { get => Powers.Has(PowerId.Burrowed); set => Set(PowerId.Burrowed, value ? 1 : 0); }
    /// <summary>Asleep (Lagavulin Matriarch): any damage through its block wakes and stuns it (AsleepPower.AfterDamageReceived).</summary>
    [JsonIgnore] public bool Asleep { get => Powers.Has(PowerId.Asleep); set => Set(PowerId.Asleep, value ? 1 : 0); }
    /// <summary>
    /// Slumber (Slumbering Beetle): each damage instance through its block takes a stack; the last one wakes it, stunned
    /// (SlumberPower.AfterDamageReceived). 0: none.
    /// </summary>
    [JsonIgnore] public int Slumber { get => Powers[PowerId.Slumber]; set => Set(PowerId.Slumber, value); }
    /// <summary>Flutter: powered-attack hits with damage through its block left before it's stunned (0 = none).</summary>
    [JsonIgnore] public int Flutter { get => Powers[PowerId.Flutter]; set => Set(PowerId.Flutter, value); }
    /// <summary>Plow / Shriek: stunned when damage gets through and leaves it at or below this HP (0 = none).</summary>
    [JsonIgnore] public int StunAtHp { get => Math.Max(Powers[PowerId.Plow], Powers[PowerId.Shriek]); set => Set(PowerId.Plow, value); }
    /// <summary>The Gambit: dies when a powered attack gets damage through.</summary>
    [JsonIgnore] public bool Gambit { get => Powers.Has(PowerId.TheGambit); set => Set(PowerId.TheGambit, value ? 1 : 0); }
    /// <summary>A power on it killed it during your turn (CreatureCmd.Kill of its owner: The Gambit's, as a powered attack gets HP through).</summary>
    public bool KilledByItsPower { get => Read(_killedByItsPower); set => _killedByItsPower = Written(value); }
    private bool _killedByItsPower;
    /// <summary>Slippery: hits that lose it at most 1 HP each, left (0 = none).</summary>
    [JsonIgnore] public int Slippery { get => Powers[PowerId.Slippery]; set => Set(PowerId.Slippery, value); }
    /// <summary>Alive when the simulation starts (deaths after that set off Crab Rage and Ravenous).</summary>
    public bool StartedAlive { get => _startedAlive; set => _startedAlive = Written(value); }
    private bool _startedAlive = true;
    /// <summary>Ravenous: an ally dying stuns it (RavenousPower.AfterDeath).</summary>
    [JsonIgnore] public bool Ravenous { get => Powers.Has(PowerId.Ravenous); set => Set(PowerId.Ravenous, value ? 1 : 0); }

    /// <summary>Its death has been handled (AfterDeath dispatched once).</summary>
    public bool DeathHandled { get => Read(_deathHandled); set => _deathHandled = Written(value); }
    private bool _deathHandled;
    /// <summary>
    /// Where the damage that killed it stands among those running (SimState.DamagesRunning as its results' hooks run), 0 for a death no damage brought:
    /// its death waits for that damage's end (CreatureCmd.Kill after its results loop), so a damage set off inside it tells only its own kills. The
    /// engine's scratch: set by the kill, read only while that damage runs.
    /// </summary>
    [JsonIgnore] internal int KilledInDamage { get => Read(_killedInDamage); set => _killedInDamage = Written(value); }
    private int _killedInDamage;
    /// <summary>
    /// Its death's AfterDeath is being told (CreatureCmd.Kill runs Hook.AfterDeath before CombatManager.RemoveCreature and
    /// Creature.RemoveAllPowersAfterDeath): it's still in the fight with its powers on, so they answer whether the fight ends (SimEngine.FightEnding)
    /// for every listener told before its own (your relics before an Infested Parasite's Wrigglers come in). The engine's scratch: set and cleared
    /// around the hooks it tells, which never branch.
    /// </summary>
    [JsonIgnore] internal bool DeathBeingTold { get => Read(_deathBeingTold); set => _deathBeingTold = Written(value); }
    private bool _deathBeingTold;

    /// <summary>Its powers the simulator reads or changes (docs/SIMULATOR.md), in the order they were applied.</summary>
    public PowerSet Powers { get => Read(_powers); set => _powers = Listened(!PowerSet.SameNames(_powers, value), Written(value)); }
    private PowerSet _powers = PowerSet.Empty;

    /// <summary>Sets a power's amount (0 removes it).</summary>
    private void Set(PowerId power, int amount) => Powers = amount == 0 ? Powers.Without(power) : Powers.With(power, amount);

    /// <summary>Its block was broken (taken from above 0 to 0 by damage) during your turn.</summary>
    public bool BlockBroken { get => Read(_blockBroken); set => _blockBroken = Written(value); }
    private bool _blockBroken;
    /// <summary>Stunned by something during your turn (not at the start).</summary>
    public bool StunnedThisTurn { get => Read(_stunnedThisTurn); set => _stunnedThisTurn = Written(value); }
    private bool _stunnedThisTurn;
    /// <summary>
    /// Its move rules (decision #307: MonsterMoveStateMachine as IntentForecast reads it, the move on screen, its moves so far, which moves attack),
    /// read by the adapter for an enemy whose power's code compares its next move (a stun that names the move after it: Asleep, Slumber). Null: not
    /// read. Fixed during a run, shared by every branch.
    /// </summary>
    [JsonIgnore] public SimMoveRules? Rules { get => _rules; set => _rules = Written(value); }
    private SimMoveRules? _rules;
    /// <summary>The move a stun this simulation gave it as the one after the stunned move (CreatureCmd.Stun's nextMoveId: StunStep.NextMove); null: none.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? NextAfterStun { get => Read(_nextAfterStun); set => _nextAfterStun = Written(value); }
    private string? _nextAfterStun;
    /// <summary>
    /// Its next move as the game has it (MonsterModel.NextMove.Id: the intent on screen), then each move a projection rolls for it (decision #411):
    /// what a teammate's move rules ask (Two-Tailed Rat's CanSummon). Null: not known (behind a hidden intent, a random roll, a creature joining).
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? NextMoveId { get => Read(_nextMoveId); set => _nextMoveId = Written(value); }
    private string? _nextMoveId;
    /// <summary>It stands in one of the encounter's slots (Creature.SlotName among EncounterModel.Slots): what SimCounted.FreeSlots counts.</summary>
    public bool InSlot { get => Read(_inSlot); set => _inSlot = Written(value); }
    private bool _inSlot;
    /// <summary>
    /// The HP a projection took from it without following it (decision #848): a loss past its first enemy turn, a loss there that would kill (SimState.EnemyLoses),
    /// an HP set lower or max HP lost, the HP its branches disagreed on where a phase put it back (SimEngine.Certain); int.MaxValue for a kill. As the damage
    /// math the projection runs works it out. At its HP or more (MayHaveDiedUnfollowed), it may be dead by then where the projection still has it standing.
    /// Never part of a branch's key: a branch merged into another leaves it the most either lost (SimState.MergeResults).
    /// </summary>
    internal int HpLossNotFollowed { get => Read(_hpLossNotFollowed); set => _hpLossNotFollowed = Written(value); }
    private int _hpLossNotFollowed;
    /// <summary>Alive in the projection, but an HP loss it didn't follow (HpLossNotFollowed) may have killed it by now (decision #848).</summary>
    internal bool MayHaveDiedUnfollowed => Alive && HpLossNotFollowed >= Hp;
    /// <summary>The least HP it may hold by now (decision #855): its HP less the losses a projection didn't follow, 0 where they reach it.</summary>
    internal int HpAtTheLeast => (int)Math.Max(0L, (long)Hp - HpLossNotFollowed);

    /// <summary>An HP loss of its a projection doesn't follow, kept (HpLossNotFollowed, decision #848); on a copy of the state's own (SimState.MutableEnemy).</summary>
    internal void LosesUnfollowed(int loss)
    {
        if (loss > 0) HpLossNotFollowed = (int)Math.Min(int.MaxValue, (long)HpLossNotFollowed + loss);
    }
    /// <summary>Its max HP (Creature.MaxHp), what a heal is capped at (decision #417); null where it isn't read (a heal of it is then unknown).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? MaxHp { get => Read(_maxHp); set => _maxHp = Written(value); }
    private int? _maxHp;
    /// <summary>
    /// Its next move's MoveState.CanTransitionAway as the game has it (decision #427: what an unforced SetMoveImmediate asks, Queen's Enrage, and a stun:
    /// decision #829), then the one a hook sets it to (SimMove.CanTransitionAway); false after a stun until its STUNNED move is made, true once a move is
    /// made; null: not known (a move not read), so an unforced switch or a stun is unknown.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? CanTransitionAway { get => Read(_canTransitionAway); set => _canTransitionAway = Written(value); }
    private bool? _canTransitionAway;
    /// <summary>It left the fight (CreatureCmd.Escape, decision #417): gone with its powers, no death of its own (DeathHandled).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Escaped { get => Read(_escaped); set => _escaped = Written(value); }
    private bool _escaped;
    /// <summary>The stunned move's code (StunStep.Move: Slumbering Beetle's WakeUpMove taking its Plating), run as it acts in the enemy turn; null: none.</summary>
    [JsonIgnore] public SimStunnedMove? StunnedMove { get => Read(_stunnedMove); set => _stunnedMove = Written(value); }
    private SimStunnedMove? _stunnedMove;
    /// <summary>
    /// Its Move is the stunned move it makes while Stunned: stunned on the board (its next move Creature.StunInternal's STUNNED), whose code the adapter
    /// reads through CreatureCmd.Stun's wrapper as the stunned move it holds (SimAdapter.Performer: Bowlbug Rock's DizzyMove clearing its IsOffBalance).
    /// Cleared once it makes it or another move is given or set.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool MoveIsStunned { get => Read(_moveIsStunned); set => _moveIsStunned = Written(value); }
    private bool _moveIsStunned;
    /// <summary>
    /// Outside a projection: the stun it holds (Stunned) was made in this enemy turn (SimEngine.StunSpent, which a projection takes the stun off at
    /// instead), so its next roll goes on from the move the stun named. False while a stun waits for its next turn: one gained in the enemy turn after
    /// its move started (decision #651: SimEngine.NextMoveAttacks), its STUNNED move not made yet.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool StunMade { get => Read(_stunMade); set => _stunMade = Written(value); }
    private bool _stunMade;
    /// <summary>
    /// Dead and kept in the fight (its powers' code keeps it there: Reattach's ShouldCreatureBeRemovedFromCombatAfterDeath), so it takes its turn as
    /// every enemy in the fight does (CombatManager.ExecuteEnemyTurn, decision #431): its Move is the one it makes then (Decimillipede's Reattach),
    /// and a heal brings it back (CreatureCmd.Heal of a dead creature).
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool KeptDead { get => Read(_keptDead); set => _keptDead = Written(value); }
    private bool _keptDead;
    /// <summary>
    /// Its HP is a roll (decision #593): it joined the fight in the simulation with an HP among several (Creature.SetUniqueMonsterHpValue: the Two-Tailed
    /// Rat's rat, Ovicopter's eggs, Fabricator's bots), or a move set it by a roll (Tough Egg's hatch: MoveSetHpAction.Rolled), each value between bounds
    /// read from the code, never the roll. Hp holds the least of them, MaxHp one, and they stand for none: anything that reads or changes its HP while it lives
    /// (damage to it, a heal, a pick of the weakest, a hook told how much its HP changed) makes what follows unknown, with why
    /// (SimEngine.HpRollRead), its max HP too; a read model's test of its HP is known where every value it may be answers alike (decision #933). A move setting both to a number makes them known again (MoveSetHpAction with Current); its HP alone set to
    /// a number no more than the least it could hold (Fur Coat's 1: decision #594) makes its HP known and its max HP not (null), so it's no longer one.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool HpRolled { get => Read(_hpRolled); set => _hpRolled = Written(value); }
    private bool _hpRolled;

    /// <summary>
    /// The creatures this enemy's move picked at random to add this turn (SimEngine.PickSpawns, decision #379), as a code of every pick in order (0: none),
    /// for the branch key alone: its field keeps only the last pick (Fabricator's _lastSpawned), so two branches that differ by an earlier pick (its
    /// defence bot) would otherwise merge before their moves run, one bot taking the other's chance (decision #593).
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int Picked { get => Read(_picked); set => _picked = Written(value); }
    private int _picked;

    /// <summary>
    /// Which monster it is was a roll (decision #598): a projection's branches joined another monster in its place (Fabricator's random bot), and the phase
    /// ends on what they share (SimEngine.Certain), so it's one creature of none of them (Monster empty, Name each of theirs), with the powers and fields
    /// every one of them has, its HP a roll. Its moves are each candidate's (ClassCandidates, decision #599: a branch per candidate's move, its chance its
    /// share); anything that tests its class (a power's code asking what monster it is, a loop over the monsters of a class) is unknown.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool ClassRolled { get => Read(_classRolled); set => _classRolled = Written(value); }
    private bool _classRolled;

    /// <summary>
    /// The monsters a creature whose class is a roll (ClassRolled) may be, each with its chance, in the order the branches had them (decision #599): the
    /// projection rolls each one's moves from its own rules, the creature's move a pick among theirs. Null for any other creature. Never changed in place.
    /// </summary>
    [JsonIgnore] internal IReadOnlyList<(string Monster, double Chance)>? ClassCandidates { get => Read(_classCandidates); set => _classCandidates = Written(value); }
    private IReadOnlyList<(string Monster, double Chance)>? _classCandidates;

    /// <summary>
    /// The chance it's in the fight at all (decision #601): below 1 for a creature a projection's branches joined in some and not in others (Fabricate's two
    /// bots against Fabricating Strike's one), which the phase ends on as one creature whose class is a roll (ClassRolled), its candidates' chances each
    /// given it's there. Each later phase is run with it and without it, a branch each with its chance (SimEngine.WhetherPresent), so what it does or
    /// what reads it (a count of the fight's creatures, a random target, a loop over every enemy) counts only where both agree. 1 everywhere else.
    /// </summary>
    [JsonIgnore] internal double PresentChance { get => Read(_presentChance); set => _presentChance = Written(value); }
    private double _presentChance = 1;

    /// <summary>Adds poison stacks (a board built for a test or a generated fight).</summary>
    public void AddPoison(int stacks)
    {
        if (stacks > 0) PoisonStacks += stacks;
    }

    /// <summary>Its HP when your end of turn is over (before its turn), for the outcome audit.</summary>
    public int HpAtTurnEnd { get => Read(_hpAtTurnEnd); set => _hpAtTurnEnd = Written(value); }
    private int _hpAtTurnEnd;

    /// <summary>
    /// Its hits through block when your end of turn is over (before its turn), for the outcome audit, which counts the hits of your
    /// end of turn; UnblockedInstances goes on through its turn (Necro Mastery when it hits Osty), which wake rules want.
    /// </summary>
    public int UnblockedAtTurnEnd { get => Read(_unblockedAtTurnEnd); set => _unblockedAtTurnEnd = Written(value); }
    private int _unblockedAtTurnEnd;

    /// <summary>
    /// Its block and whether it was broken as your turn ended, held through the enemies' turn (which clears it and gives its moves' block) and
    /// their turn's end, then put back: what the outcome reads (SimEngine.EnemyTurn, TurnEndBlockBack). -1 outside the enemies' turn.
    /// </summary>
    [JsonIgnore] internal int TurnEndBlock { get => Read(_turnEndBlock); set => _turnEndBlock = Written(value); }
    private int _turnEndBlock = -1;
    [JsonIgnore] internal bool TurnEndBlockBroken { get => Read(_turnEndBlockBroken); set => _turnEndBlockBroken = Written(value); }
    private bool _turnEndBlockBroken;

    /// <summary>The forecast's move it makes in a projected turn (decision #304: SimEngine.Project), by id; null outside a projection.</summary>
    [JsonIgnore] internal string? ProjectedMove { get => Read(_projectedMove); set => _projectedMove = Written(value); }
    private string? _projectedMove;

    /// <summary>Why its move in a projected turn isn't known (past its rules' first random pick, or unread): the branch is unknown from its move on.</summary>
    [JsonIgnore] internal string? MoveUnknown { get => Read(_moveUnknown); set => _moveUnknown = Written(value); }
    private string? _moveUnknown;

    /// <summary>
    /// A projected turn's move the forecast doesn't give it (past its rules' first random pick, decision #308): it isn't certain, so what it would do
    /// isn't counted; its powers act as ever.
    /// </summary>
    [JsonIgnore] internal bool MoveNotForecast { get => Read(_moveNotForecast); set => _moveNotForecast = Written(value); }
    private bool _moveNotForecast;

    /// <summary>
    /// A projection made the stunned move of a stun it gained there (SimEngine.StunSpent; not one it held as the projection started, which the forecast's
    /// walk starts from): the move after it is the stun's follow-up (Creature.StunInternal: the move it names, or the last it rolled), so the moves the
    /// forecast read from the board no longer follow. What the projection asks of an enemy whose moves are given (decision #827).
    /// </summary>
    [JsonIgnore] internal bool OffItsForecast { get => Read(_offItsForecast); set => _offItsForecast = Written(value); }
    private bool _offItsForecast;

    /// <summary>
    /// Each hit of its move on you in a projected turn as it lands (the damage math, before your block), in order; null for none yet. Never changed in
    /// place (shared between clones).
    /// </summary>
    [JsonIgnore] internal int[]? LandedOnYou { get => Read(_landedOnYou); set => _landedOnYou = Written(value); }
    private int[]? _landedOnYou;

    /// <summary>Some hit in LandedOnYou landed on a branch the simulator couldn't follow by then (SimState.Unmodelled): those numbers aren't known.</summary>
    [JsonIgnore] internal bool LandedUnknown { get => Read(_landedUnknown); set => _landedUnknown = Written(value); }
    private bool _landedUnknown;

    [JsonIgnore]
    public bool Alive => Hp > 0;

    /// <summary>It's dead, or it died and its code brought it back (Revived): what a play's kills count (SimOutcome.KilledByPlayInAny).</summary>
    [JsonIgnore]
    public bool Died => !Alive || Revived;

    /// <summary>
    /// What its powers read from their code keep of their own (decision #195: a field or property each stores and reads, "Model.Field" → its
    /// value), seeded from the game and followed by their programs. Never changed in place (shared between clones).
    /// </summary>
    public NamedCounts Fields { get => Read(_fields); set => _fields = Written(value); }
    private NamedCounts _fields = NamedCounts.Empty;

    /// <summary>Copies the numbers; the attack list never changes during a run, so it's shared. The copy is its state's own.</summary>
    public SimEnemy Clone()
    {
#if DEBUG
        if (_retired) throw new InvalidOperationException(RetiredUse);
#endif
        var enemy = (SimEnemy)MemberwiseClone();
        enemy._alsoHeldBy = 0;
#if DEBUG
        enemy._retired = false;
#endif
        return enemy;
    }

    /// <summary>
    /// Its own branch key (Hash's numbers, mixed into one), its part of SimState.Key. <paramref name="keep"/> (a state inside a run, whose enemies are
    /// its thread's alone: decision #107): kept on it until it's changed (every change goes through a setter, which forgets it: Written), so an enemy
    /// shared by many branches, or one no step changes, is hashed once rather than for every key (decision #547). Under the test switch
    /// (SimState.GuardBranches) the kept key is worked out again and held to the one kept, so a change that went around the setters fails.
    /// </summary>
    internal long KeyOf(bool keep)
    {
        if (keep && _keptKey != 0)
        {

#if DEBUG
            if (SimState.GuardBranches)
            {
                var check = new BranchKey();
                Hash(ref check);
                if (check.Value != _keptKey) throw new InvalidOperationException($"an enemy's kept key isn't its key any more: {Name} (id {Id}) was changed around its setters (SimEnemy.KeyOf)");
            }
#endif
            return _keptKey;
        }
        var key = new BranchKey();
        Hash(ref key);
        if (keep) _keptKey = key.Value;
        return key.Value;
    }

    /// <summary>
    /// The key KeyOf kept, until a setter changes the enemy (Written); 0: none (a key that is 0 is worked out each time). A copy keeps it (the same
    /// numbers).
    /// </summary>
    private long _keptKey;

    /// <summary>For branch keys (KeyOf): every number that can differ between branches of one run.</summary>
    private void Hash(ref BranchKey key)
    {
        key.Add(Id); key.Add(Hp);
        HashButIdAndHp(ref key);
    }

    /// <summary>
    /// The same creature as <paramref name="other"/> in all but its id and its HP (decision #580): two creatures one death added that joined untouched
    /// (their HP still their max), of the same monster, with the same powers, fields, moves and spawns of their own, and everything else the branch key
    /// holds, in the same slot and hittable alike. Which of them holds which HP then tells them apart only through their place in the enemies' order.
    /// </summary>
    internal bool SameButHp(SimEnemy other)
    {
        if (Name != other.Name || Monster != other.Monster || ClassRolled != other.ClassRolled || AddedBy != other.AddedBy || InSlot != other.InSlot || Hittable != other.Hittable
            || Escaped != other.Escaped || DeathSetsOffFatal != other.DeathSetsOffFatal || Poison != other.Poison || CanTransitionAway != other.CanTransitionAway
            || MaxHp != Hp || other.MaxHp != other.Hp
            || !ReferenceEquals(Spawns, other.Spawns) || !ReferenceEquals(SetMoves, other.SetMoves) || !ReferenceEquals(Rules, other.Rules)
            || !ReferenceEquals(Intent, other.Intent) || !ReferenceEquals(Move, other.Move)
            || !(ReferenceEquals(TeammateHits, other.TeammateHits) || TeammateHits.Count == 0 && other.TeammateHits.Count == 0)) return false;
        var mine = new BranchKey();
        HashButIdAndHp(ref mine);
        var theirs = new BranchKey();
        other.HashButIdAndHp(ref theirs);
        return mine.Value == theirs.Value;
    }

    /// <summary>Hash's numbers after the id and the HP.</summary>
    private void HashButIdAndHp(ref BranchKey key)
    {
        key.Add(Block); key.Add(UnblockedInstances); key.Add(DiedBeforeActing ? 1 : 0);
        key.Add(Stunned ? 1 : 0); key.Add(IntendsToAttack ? 1 : 0); key.Add(BlockBroken ? 1 : 0); key.Add(KilledByItsPower ? 1 : 0);
        key.Add(MoveBlock); key.Add(Revived ? 1 : 0); key.Add(RevivedBeforeActing ? 1 : 0);
        key.Add(TurnEndBlock); key.Add(TurnEndBlockBroken ? 1 : 0);
        if (HpShownInfinite) key.Add(-95);
        if (ProjectedMove != null || MoveUnknown != null || LandedOnYou != null || LandedUnknown || MoveNotForecast)
        {
            // A projected turn (decision #304): branches that gave it another move, or where its hits landed otherwise, stay apart.
            key.Add(-91); key.Add(ProjectedMove?.GetHashCode() ?? 0); key.Add(MoveUnknown?.GetHashCode() ?? 0); key.Add(LandedUnknown ? 1 : 0); key.Add(MoveNotForecast ? 1 : 0);
            if (LandedOnYou != null) { key.Add(LandedOnYou.Length); foreach (var hit in LandedOnYou) key.Add(hit); }
        }
        if (NextAfterStun != null || StunnedMove != null) { key.Add(-92); key.Add(NextAfterStun?.GetHashCode() ?? 0); key.Add(StunnedMove?.Name.GetHashCode() ?? 0); }
        if (NextMoveId != null) { key.Add(-93); key.Add(NextMoveId.GetHashCode()); }
        if (MoveIsStunned) key.Add(-94);
        if (StunMade) key.Add(-89);
        if (OffItsForecast) key.Add(-88);
        if (KeptDead) key.Add(-95);
        if (HpRolled) key.Add(-98);
        if (ClassRolled) key.Add(-96);
        if (ClassCandidates != null) HashCandidates(ref key);
        if (PresentChance != 1) { key.Add(-90); key.Add(BitConverter.DoubleToInt64Bits(PresentChance).GetHashCode()); }
        if (Picked != 0) { key.Add(-99); key.Add(Picked); }
        Powers.Hash(ref key); // Hardened Shell, Curl Up, Skittish, Burrowed, Asleep, Slumber, Flutter, Plow, The Gambit, Slippery...
        Fields.Hash(ref key);
        key.Add(Hits.Count); foreach (var hit in Hits) key.Add(hit);
    }

    /// <summary>The monsters a creature whose class is a roll may be, and each one's chance (decision #599), for the branch keys.</summary>
    private void HashCandidates(ref BranchKey key)
    {
        key.Add(-97);
        key.Add(ClassCandidates!.Count);
        foreach (var (monster, chance) in ClassCandidates)
        {
            key.Add(monster.GetHashCode());
            key.Add(BitConverter.DoubleToInt64Bits(chance).GetHashCode());
        }
    }

    /// <summary>
    /// A projection's key (decision #308): what it follows of an enemy (its powers and what they keep, its move, its stun, what its move gave and
    /// landed), not its HP, block or what hit it.
    /// </summary>
    internal void ForecastHash(ref BranchKey key)
    {
        key.Add(Id); key.Add(Stunned ? 1 : 0); key.Add(IntendsToAttack ? 1 : 0); key.Add(MoveBlock);
        key.Add(-91); key.Add(ProjectedMove?.GetHashCode() ?? 0); key.Add(MoveUnknown?.GetHashCode() ?? 0); key.Add(LandedUnknown ? 1 : 0); key.Add(MoveNotForecast ? 1 : 0);
        if (LandedOnYou != null) { key.Add(LandedOnYou.Length); foreach (var hit in LandedOnYou) key.Add(hit); }
        key.Add(-92); key.Add(NextAfterStun?.GetHashCode() ?? 0); key.Add(StunnedMove?.Name.GetHashCode() ?? 0);
        if (NextMoveId != null) { key.Add(-93); key.Add(NextMoveId.GetHashCode()); }
        if (MoveIsStunned) key.Add(-94);
        if (OffItsForecast) key.Add(-88);
        if (KeptDead) key.Add(-95);
        if (HpRolled) key.Add(-98);
        if (ClassRolled) key.Add(-96);
        if (ClassCandidates != null) HashCandidates(ref key);
        if (PresentChance != 1) { key.Add(-90); key.Add(BitConverter.DoubleToInt64Bits(PresentChance).GetHashCode()); }
        if (Picked != 0) { key.Add(-99); key.Add(Picked); }
        Powers.Hash(ref key);
        Fields.Hash(ref key);
        key.Add(Hits.Count); foreach (var hit in Hits) key.Add(hit);
    }
}

/// <summary>
/// An enemy's move rules, for comparing its next move (decision #307): its MoveGraph, the move on screen, the moves it was given this fight (that one
/// last) and which moves show an attack (an Attack or Death Blow intent: MonsterModel.IntendsToAttack). Pure data, shared.
/// </summary>
public sealed record SimMoveRules(MoveGraph Graph, string Current, IReadOnlyList<string> Log, IReadOnlySet<string> Attacks)
{
    /// <summary>
    /// The move states its monster keeps in properties of its own, by property (TerrorEel's TerrorState: "TERROR_MOVE"), for a stun whose code names
    /// one (StunStep.NextMoveOf, decision #571); null: none.
    /// </summary>
    public IReadOnlyDictionary<string, string>? States { get; init; }
}

/// <summary>
/// A stunned move's code, compiled from its stun's read model (StunStep.Move): run on its owner as it acts. Shared, never changed.
/// <paramref name="OwnMove"/>: the move of its own the stunned move is (MoveStunAction.StunnedAs, decision #647), which a projection rolls in its
/// place, that move's code given there; null: none.
/// </summary>
public sealed record SimStunnedMove(string Name, Func<SimState, int, IEnumerable<SimState>> Run, string? OwnMove = null);

/// <summary>
/// A card in hand that acts when its owner's turn ends: its class name, its title, and this copy's own value its OnTurnEndInHand deals (decisions #505,
/// #506: ReadModel.InHandValue, its Damage or HpLoss as the copy has it, a Wither Aeonglass made stronger its own); 0 for one that deals none of its values
/// (Regret, decision #503, whose own fields say what it does).
/// </summary>
public sealed record TurnEndCard(string Card, string Title, int Amount)
{
    /// <summary>
    /// The card itself as the hooks see it (its class, type, affliction...): the cardSource its OnTurnEndInHand passes its damage (Burn's
    /// CreatureCmd.Damage(..., this, null)). Null when it wasn't read (a test's, an older report's): a card of its class.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public SimCard? Source { get; init; }

    /// <summary>
    /// What it does as the turn ends once upgraded (its upgraded copy's, read at the board while a card of yours upgrades every card of your hand:
    /// decision #363); null when that isn't read (an upgrade of it then is unknown: SimPlayer.UpgradableAtTurnEnd counts it).
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public TurnEndCard? Upgraded { get; init; }

    /// <summary>
    /// The copy's own fields its class's code keeps (decision #503: Regret's CardsInHand, the count its BeforeSideTurnEnd stores and its OnTurnEndInHand
    /// deals), by field name; null: none set (every one where a new card starts, 0). Never kept empty, so a copy whose fields went back to 0 is one that
    /// never had any. Only a simulation sets them: every copy's are 0 at a decision (each one in hand at a turn's end acts there, and its code sets 0 back).
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public NamedCounts? Fields { get; init; }

    /// <summary>
    /// It's Ethereal by its own keywords (decision #508: a Burn Sculpting Strike picked): CombatManager.DoTurnEnd leaves it out of the Ethereal cards it exhausts
    /// first, and exhausts it right after it acts (ResolveTurnEndCardEffects: CardCmd.Exhaust, causedByEthereal). It's counted among SimPlayer.Fading too, as
    /// every Ethereal card in hand is, so the hand's changes go as before.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool Ethereal { get; init; }

    /// <summary>
    /// It's Ethereal only through a keyword pass the simulator runs (decision #508: Hex's on a Hexed Burn, decision #481), by these facts: asked again as it acts,
    /// as the game reads its keywords then (its facts are among SimPlayer.KeywordFading too); null where it isn't.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public SimCard? EtherealByPasses { get; init; }

    /// <summary>Its class, title and amount, as the record printed them before it carried its card: what tells two apart (a draw profile's key).</summary>
    public override string ToString() => $"TurnEndCard {{ Card = {Card}, Title = {Title}, Amount = {Amount} }}";
}

/// <summary>The slot a creature joins in (CreatureCmd.Add's slot argument), as SimSpawn.Slot.</summary>
public enum SimSpawnSlot
{
    /// <summary>Not read: the encounter's free slots aren't known once it has joined.</summary>
    Unread,
    /// <summary>A slot that isn't one of the encounter's (none given, or a name it doesn't list).</summary>
    Outside,
    /// <summary>One of the encounter's slots, named in its code (Fogmog's "illusion", where the encounter lists it).</summary>
    Named,
    /// <summary>
    /// A slot of the encounter no enemy stands in (EncounterModel.GetNextSlot, or the code's own pick of one: Two-Tailed Rat's LastOrDefault), none
    /// when every slot is taken.
    /// </summary>
    Free,
}

/// <summary>
/// A power a fight's own listener gives a creature joining it (SimSpawn.JoinPowers, decisions #695, #701): its amount, applied by no one, unless the
/// creature has <see cref="Without"/> as the listener runs (Waterfall Giant's dominion's Explosive, given to no Minion: its Where(c =&gt; !c.HasPower&lt;MinionPower&gt;())).
/// </summary>
public sealed record SimJoinPower(PowerId Power, int Amount)
{
    /// <summary>A power the creature joining has that keeps this one off it, tested as the listener runs; null: given to every enemy joining.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public PowerId? Without { get; init; }
}

/// <summary>
/// A creature an enemy's death adds to the fight (SimEnemy.Spawns): its name, and every HP it can start with, each equally likely
/// (Creature.SetUniqueMonsterHpValue: a value in its range no other enemy has, then ScaleMonsterHpForMultiplayer). It joins with a
/// move that does nothing this turn (the gremlins' SPAWNED_MOVE: a stun intent).
/// </summary>
public sealed record SimSpawn(string Name, IReadOnlyList<int> Hp)
{
    /// <summary>The powers it starts with (its AfterAddedToRoom's, read from its code: decision #195).</summary>
    public PowerSet Powers { get; init; } = PowerSet.Empty;

    /// <summary>The power whose AfterDeath adds it (Infested, Stock, Surprise): its SpawnStep adds it.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public PowerId? Source { get; init; }

    /// <summary>
    /// Where in its source's AfterDeath the CreatureCmd.Add that adds it is (its code offset: decision #345), so each read SpawnStep takes its own
    /// creatures, whatever a condition on another add left out; null for one any add of its source takes (a source whose code wasn't read).
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? At { get; init; }

    /// <summary>Its monster's class (SimEnemy.Monster), as a power's code tests it; null for one not read.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Monster { get; init; }

    /// <summary>
    /// Why what follows its joining isn't simulated: a listener of Hook.AfterCreatureAddedToCombat on the board that the simulator runs no model for
    /// (none since Fur Coat's was read: decision #594), read by the adapter; null: every listener there is run (SimEngine.AddedToCombat).
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? JoinUnread { get; init; }

    /// <summary>
    /// The powers the fight's own listeners of Hook.AfterCreatureAddedToCombat give it as it joins, in their order, after every creature's listener
    /// (CombatState's listener order: the run's modifiers, then a Dread act's dominion: Murderous's Strength, Kaiser Crab's dominion's Plating, Waterfall
    /// Giant's dominion's Explosive unless it's a Minion), each applied by no one, read by the adapter from their code (decisions #695, #701:
    /// SimAdapter.JoinReading); null: none gives it any.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<SimJoinPower>? JoinPowers { get; init; }

    /// <summary>
    /// Each value of <see cref="Hp"/> before the multiplayer scaling, in the same order (what Creature.SetUniqueMonsterHpValue compares with the HP
    /// of the enemies in the fight); null: the same as Hp (one player).
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<int>? RawHp { get; init; }

    /// <summary>
    /// Every HP of its monster's range (MinInitialHp to MaxInitialHp), scaled as <see cref="Hp"/> is, in order (decision #597): what
    /// Creature.SetUniqueMonsterHpValue picks from as it joins, less the max HP of every enemy in the fight then, the whole of it when none is left
    /// (SimEngine.JoiningHps). Null: not read (a state written before it), and <see cref="Hp"/>, the values the board left free, stands in for it.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<int>? RangeHp { get; init; }

    /// <summary>Each value of <see cref="RangeHp"/> before the multiplayer scaling, in the same order; null: the same as RangeHp (one player).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<int>? RangeRawHp { get; init; }

    /// <summary>
    /// It's made as it's added (CreatureCmd.Add&lt;T&gt;, CreatureCmd.Add(monster, ...): CombatState.CreateCreature there), so its HP is none that the
    /// creatures the same death added before it joined with (Infested's Wrigglers: 5, then 4, then 3, then 2 values left). False: made before any of
    /// them joined (Surprise's Fat Gremlin, made first).
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool UniqueFromEarlier { get; init; }

    /// <summary>
    /// The numbers of its own its move rules ask (decision #411: MonsterCounter, Two-Tailed Rat's TurnsUntilSummonable), as a new monster of its class has
    /// them (read on the game's monster before it joins): what its fields start with once it has joined.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public NamedCounts Fields { get; init; } = NamedCounts.Empty;

    /// <summary>Its next move as it joins, before its first roll (a new monster's NextMove, a MoveState with no move): what a teammate's rules ask of it.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? NextMoveId { get; init; }

    /// <summary>
    /// Whether the next move it joins with on the players' turn can transition away (MoveState.CanTransitionAway, decision #830): its first move, which
    /// CombatManager.AfterCreatureAdded rolls as it joins then (its move rules' first state, or every move a first roll can reach where they agree),
    /// never made yet, so false only for one it must make once first (MustPerformOnceBeforeTransitioning). What a stun on it then asks (SimEngine.StunTakes).
    /// Null: not read.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? RolledCanTransitionAway { get; init; }

    /// <summary>
    /// Whether the next move it joins with on the enemies' turn can transition away (decision #830): the move a new monster holds before its first roll
    /// (MonsterModel.NextMove's first value), which no roll replaces until the players' turn starts. Null: not read.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? UnrolledCanTransitionAway { get; init; }

    /// <summary>The slot it joins in (CreatureCmd.Add's slot), read from its code: what the encounter's free slots count (SimCounted.FreeSlots).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public SimSpawnSlot Slot { get; init; }

    /// <summary>
    /// Why the adapter couldn't read it (a creature its source's code adds that it can't set up or count: SimAdapter.SpawnGaps), when it couldn't: its
    /// death makes the simulation unknown, never a death that adds nothing. Null: read.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Unread { get; init; }

    /// <summary>
    /// The amount of its source power on the dying creature it was read with, where its code reads that amount on the way to adding it or setting
    /// it up (StockPower's base.Amount: the next Axebot's StockAmount, its HP and Stock): a play or a turn can change it before the death, so the
    /// death asks it as it runs (SimEngine.Spawn), and another amount then makes the death unknown, never the board's creature (decision #315).
    /// Null: its code reads nothing a play can change.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? ReadAtAmount { get; init; }

    /// <summary>
    /// The creatures its own death adds once it has joined (its SimEnemy.Spawns: Stock's next Axebot's own next), read by the adapter from the powers
    /// it joins with, made off the board (decision #555: SimAdapter.JoinedSpawnsOf). Null: none read (it joins with no power whose death adds one, or
    /// its adds weren't read), so a death of it that would add one is unknown (decision #554).
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<SimSpawn>? Spawns { get; init; }
}

/// <summary>
/// A move a power's code sets an enemy to (MonsterModel.SetMoveImmediate: Waterfall Giant's AboutToBlowState), as the adapter reads it from that
/// monster: its attack's hits on you (its intent's), and its steps as its code runs them (SimEnemy.Move's; null: its hits alone).
/// </summary>
public sealed record SimMove(IReadOnlyList<int> Hits, IReadOnlyList<SimAction>? Actions)
{
    /// <summary>Its MoveState's id (Queen's ENRAGE_MOVE): the enemy's next move once it's set (SimEnemy.NextMoveId); null where it isn't read.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Id { get; init; }

    /// <summary>Its MoveState's CanTransitionAway as read (decision #427): what an unforced SetMoveImmediate asks of it once it's the next move; null: not read.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? CanTransitionAway { get; init; }

    /// <summary>Only its id and CanTransitionAway are read (a hidden intent, a move not read whole): what compares a next move with it, never what it does.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool IdOnly { get; init; }
}

public sealed class SimPlayer : IJsonOnDeserialized
{
    public int Block;

    /// <summary>
    /// The copies followed for this player (decision #549) as the board holds them: the ones in their exhaust pile join that pile's list at its end
    /// (ExhaustCards, decision #746: each as what it is there and its own profile), the rest are Copies.
    /// </summary>
    public void HoldCopies(IEnumerable<SimFollowedCopy>? held)
    {
        List<SimFollowedCopy>? rest = null;
        foreach (var copy in held ?? Array.Empty<SimFollowedCopy>())
        {
            if (copy.Pile != SimCopyPile.Exhaust) (rest ??= new()).Add(copy);
            else if (ExhaustCards is { Whole: true } whole && CopyListedAt(whole, copy.Card) is var at and >= 0)
                ExhaustCards = whole.With(whole.Cards.Select((card, index) => index == at ? card with { Pile = copy.Card } : card).ToList());
            else ExhaustCards = (ExhaustCards ?? SimExhaustList.Followed).Appended(new SimExhaustedCard(copy.Card.Exhausted ?? copy.Card) { Pile = copy.Card });
        }
        Copies = rest;
    }

    /// <summary>In a list read whole, the first card that is what <paramref name="copy"/> is there and isn't yet known as a card of its own (-1: none).</summary>
    private static int CopyListedAt(SimExhaustList whole, SimDrawCard copy)
    {
        var key = (copy.Exhausted ?? SimDrawCard.UnlistedExhausted).Key;
        for (var i = 0; i < whole.Cards.Count; i++)
            if (whole.Cards[i].Pile == null && whole.Cards[i].Listed.Key == key) return i;
        return -1;
    }

    /// <summary>A start state written before decision #746 held its exhaust pile's copies in Copies: they're read into the pile's list.</summary>
    void IJsonOnDeserialized.OnDeserialized()
    {
        if (Copies?.Any(copy => copy.Pile == SimCopyPile.Exhaust) == true) HoldCopies(Copies);
    }

    /// <summary>
    /// Their character's class name (Ironclad, Silent...), fixed for the fight: a read model's roll of "your character's" pool is that character's
    /// cards (SimPoolSource.For, decision #694). Null where it wasn't read (a test's, an older report's): every character's.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? Character;

    private void Set(PowerId power, int amount) => Powers = amount == 0 ? Powers.Without(power) : Powers.With(power, amount);
    private void SetRelic(RelicId relic, int amount) => Relics = amount == 0 ? Relics.Without(relic) : Relics.With(relic, amount);

    /// <summary>Their powers the simulator reads or changes, in the order they were applied (docs/SIMULATOR.md).</summary>
    public PowerSet Powers { get => _powers; set => _powers = Listened(_powers, value); }
    private PowerSet _powers = PowerSet.Empty;
    /// <summary>Their relics the simulator models, in relic order, with each one's counter (Amount) and flag (Data).</summary>
    public RelicSet Relics { get => _relics; set => _relics = Listened(_relics, value); }
    private RelicSet _relics = RelicSet.Empty;
    /// <summary>
    /// The cards in their piles that listen for a hook the simulator models (SimEngine.Listeners: the game lists every card in every
    /// pile after the player's relics, potions and orbs), by class, with how many copies, in the order the game lists them (hand,
    /// draw, discard, exhaust); and the ones something on this board can make into their piles. Read by the adapter and fixed
    /// during a simulation: a card's model acts only on its own cards' events (the card drawn, the cards in hand).
    /// </summary>
    public CardSet Cards { get => _cards; set => _cards = Listened(_cards, value); }
    private CardSet _cards = CardSet.Empty;

    /// <summary>
    /// What the listener cache checks them by (ListenerStamps): a new number whenever a set they listen with gets other names, or their hooks go off.
    /// Their copies keep it.
    /// </summary>
    internal long ListenerStamp = ListenerStamps.Next();

    /// <summary>A set they listen with, changed to <paramref name="now"/>: a new stamp where its names differ (an amount alone changes no listener).</summary>
    private NamedSet<TName> Listened<TName>(NamedSet<TName> before, NamedSet<TName> now) where TName : IEquatable<TName>
    {
        if (!NamedSet<TName>.SameNames(before, now)) ListenerStamp = ListenerStamps.Next();
        return now;
    }
    /// <summary>
    /// What they played this turn, as the hooks count it (the game's CardPlaysStarted and CardPlaysFinished), under SimKeys.Plays: "Started",
    /// "Started:Attack", "Finished:Skill", "Finished#Shiv" (by tag)... Each play of a replay counts. With them, the history ledger's other
    /// counts of this turn (decision #191: each HistoryQuery of SimState.History scoped to this turn, under its Key), seeded from the game's
    /// log and counted forward as the simulation goes; all of it starts over when the enemies' turn starts.
    /// </summary>
    public NamedCounts Turn = NamedCounts.Empty;
    /// <summary>
    /// The history ledger's counts over the whole fight (decision #191: each HistoryQuery of SimState.History scoped to the fight, under its
    /// Key), seeded from the game's log and counted forward. An entry whose Data is 1 had an event whose card wasn't read: its count isn't known.
    /// </summary>
    public NamedCounts Fight = NamedCounts.Empty;
    /// <summary>
    /// What their powers and relics read from their code keep of their own (decision #195: a field or property each stores and reads, as
    /// Kunai's AttacksPlayedThisTurn, "Model.Field" → its value), seeded from the game and followed by their programs. Never changed in place
    /// (shared between clones).
    /// </summary>
    public NamedCounts Fields = NamedCounts.Empty;

    // Powers that react or act at end of turn.
    [JsonIgnore] public int Juggernaut { get => Powers[PowerId.Juggernaut]; set => Set(PowerId.Juggernaut, value); }
    [JsonIgnore] public int Plating { get => Powers[PowerId.Plating]; set => Set(PowerId.Plating, value); }
    [JsonIgnore] public int FeelNoPain { get => Powers[PowerId.FeelNoPain]; set => Set(PowerId.FeelNoPain, value); }
    // End-of-turn powers and relics, as views onto their entries (the models read the entries: Sim/Models/EndOfTurnModels.cs).
    /// <summary>Hailstorm (amount; the Frost orbs it needs are its FrostOrbs value, read from its code).</summary>
    [JsonIgnore] public int Hailstorm { get => Powers[PowerId.Hailstorm]; set => Set(PowerId.Hailstorm, value); }
    /// <summary>The Bomb's damage when it goes off this turn end (its last tick: amount 1; Data = its damage), else 0.</summary>
    [JsonIgnore] public int ConsumingShadow { get => Powers[PowerId.ConsumingShadow]; set => Set(PowerId.ConsumingShadow, value); }
    [JsonIgnore] public int Thorns { get => Powers[PowerId.Thorns]; set => Set(PowerId.Thorns, value); }
    [JsonIgnore] public int FlameBarrier { get => Powers[PowerId.FlameBarrier]; set => Set(PowerId.FlameBarrier, value); }
    /// <summary>
    /// Inferno: each time you lose HP on your turn, this much damage to every enemy (InfernoPower.AfterDamageReceived:
    /// UnblockedDamage &gt; 0 while it's their side's turn; unpowered). Any player's (the model is the owner's).
    /// </summary>
    [JsonIgnore] public int Inferno { get => Powers[PowerId.Inferno]; set => Set(PowerId.Inferno, value); }

    // Hand and turn counters.
    public int HandCount;
    /// <summary>
    /// Their cards being played from their hand: each has left it (the game moves it before it plays), but HandCount counts it until
    /// it resolves (CardResolved), so a draw meanwhile has its slot (SimEngine.DrawOne). More than one when a play plays another
    /// (Hellraiser's Strike, drawn by a card being played).
    /// </summary>
    public int PlayingFromHand;
    /// <summary>
    /// Cards counted in HandCount that you may have skipped taking (a pick you may skip: CardEventAction.YouMaySkip, decision #408): the hand holds
    /// HandCount less up to this many. What reads the hand's size or room where that changes it is unknown (SimEngine.ReadsHandSize, SimEngine.RoomFor).
    /// </summary>
    public int MaybeSkipped;
    /// <summary>
    /// The most cards in their hand that may keep Retain through the turn's end flush (decision #707: CardModel.ShouldRetainThisTurn): the adapter's count
    /// of the hand's cards that do as the board stands, and one more for each card that joins the hand in the simulation and may keep it (decision #709: a
    /// drawn, taken or made card whose profile is read counts only where it keeps Retain or something on its owner gives a card Retain as it joins, one whose
    /// profile isn't read and a play's own change to the hand always), each card given Retain in hand (a pick's; every card there as a power that gives
    /// Retain lands; the cards an upgrade of the hand gives it, RetainIfUpgraded). Never fewer than the cards that keep it; a card leaving the hand doesn't
    /// lower it (which one left isn't followed).
    /// </summary>
    public int MayRetain;
    /// <summary>
    /// The most cards in their hand that don't keep Retain and whose upgrade gives it (decision #709: Dredge, Scrawl): the adapter's count of the hand's, and
    /// each card of that profile joining it. An upgrade of the hand counts them among MayRetain (SimEngine.UpgradeInHand).
    /// </summary>
    public int RetainIfUpgraded;
    /// <summary>
    /// Cards counted in HandCount the turn's end flush may have taken (decision #707): the hand after it holds HandCount less up to this many, as which cards
    /// kept Retain isn't followed card by card. What reads the hand's size or room where that changes it is unknown (SimEngine.ReadsHandSize,
    /// SimEngine.RoomFor), as for MaybeSkipped.
    /// </summary>
    public int MaybeFlushed;
    /// <summary>Arrows they can shoot now (PlayerCombatState.AvailableArrowCount; the Fool).</summary>
    public int Arrows;
    /// <summary>Energy now (PlayerCombatState.Energy): Pael's Tears.</summary>
    public int Energy;
    /// <summary>Ethereal cards in hand that exhaust at end of turn.</summary>
    public int Fading;
    /// <summary>
    /// The types of those cards (decision #445), where a listener on the board tests the type of a card exhausted (SimAdapter.AsksTakenType: Burning
    /// Sticks): what each Ethereal exhaust as the turn ends tells its listeners. A card whose type isn't known is None; a list that isn't Fading's count
    /// tells none. Null: not kept. Never changed in place (shared between clones).
    /// </summary>
    public IReadOnlyList<SimCardType>? FadingTypes;

    /// <summary><paramref name="count"/> Ethereal cards of <paramref name="type"/> (None: not known) joined the hand: FadingTypes, where it's kept.</summary>
    internal void FadingJoins(SimCardType type, int count = 1)
    {
        var types = FadingTypes;
        if (types == null || count <= 0) return;
        var joined = new List<SimCardType>(types.Count + count);
        joined.AddRange(types);
        for (var i = 0; i < count; i++) joined.Add(type);
        FadingTypes = joined;
    }

    /// <summary>
    /// An Ethereal card of <paramref name="type"/> left the hand: one of that type goes from FadingTypes, or one not known; a card of no known type leaves one
    /// where they're all alike, and otherwise none is known any more. One the list doesn't hold leaves it as it is (its count then isn't Fading's: none told).
    /// </summary>
    internal void FadingLeaves(SimCardType type)
    {
        var types = FadingTypes;
        if (types is not { Count: > 0 }) return;
        var at = IndexOf(types, type);
        if (at < 0) at = IndexOf(types, SimCardType.None);
        var alike = true;
        for (var i = 1; i < types.Count; i++) alike &= types[i] == types[0];
        if (at < 0 && type == SimCardType.None) at = 0;
        if (at < 0) return;
        var left = new List<SimCardType>(types.Count - 1);
        for (var i = 0; i < types.Count; i++)
            if (i != at) left.Add(type == SimCardType.None && !alike ? SimCardType.None : types[i]);
        FadingTypes = left;
    }

    private static int IndexOf(IReadOnlyList<SimCardType> types, SimCardType type)
    {
        for (var i = 0; i < types.Count; i++)
            if (types[i] == type) return i;
        return -1;
    }

    /// <summary>The hand's Ethereal cards are gone (the whole hand left it, a turn began): FadingTypes empty, where it's kept.</summary>
    internal void FadingCleared()
    {
        if (FadingTypes is { Count: > 0 }) FadingTypes = Array.Empty<SimCardType>();
    }
    /// <summary>
    /// Cards in hand an upgrade could change as the turn ends: upgradable, and Ethereal or acting in hand at end of turn (Burn). A random
    /// upgrade of cards in hand (a card's CardCmd.Upgrade of random ones: SimEngine.UpgradeInHand) can't be followed while there are any;
    /// with none, nothing it upgrades acts before the turn is over.
    /// </summary>
    public int UpgradableAtTurnEnd;
    /// <summary>
    /// How many of those (UpgradableAtTurnEnd) are read for what Dampen's removal makes of them (decision #924: Ethereal still with its
    /// upgrade back, or one it took nothing off); a card that joined the hand since isn't. Below 0: one it took upgrades off isn't.
    /// </summary>
    public int GiveBackRead;
    /// <summary>
    /// Cards in their draw or discard pile were upgraded in this simulation (Apotheosis, Drain Power: SimEngine.UpgradeCards): a card drawn, taken or
    /// played from there whose profile an upgrade could change (SimDrawCard.Upgradable) isn't known then.
    /// </summary>
    public bool PilesUpgraded;
    /// <summary>
    /// Your draw pile and discard pile by profile (decision #90): draws come from it, and what's drawn joins the hand. Null: draws
    /// are only counted (a teammate's; tests that don't set it).
    /// </summary>
    public SimDrawPile? Draw;
    /// <summary>
    /// The draw profile of each card something on this board can make into this player's draw pile (Personal Hive's Dazed, Biiig Hug's
    /// Soot), by the card's class name, as the adapter reads them for this board: SimEngine.IntoDrawPile. Null: none.
    /// </summary>
    public IReadOnlyDictionary<string, SimDrawCard>? MadeCards;
    /// <summary>
    /// The affliction every card of theirs made into the fight takes as it enters, whatever card it is (decision #740: Hex's Hexed, a listener's
    /// AfterCardEnteredCombat whose tests hold for any card of theirs with none, its affliction one that afflicts any card), as the adapter reads it for this
    /// board: a made card with no profile read (MadeCards) has it (SimEngine.AddToHand). None: none, or one that depends on which card it is.
    /// </summary>
    public SimAffliction MadeAfflicted;
    /// <summary>The cards in their exhaust pile (Pact's End's test): read from the game, one more for each card exhausted (CardEvent.Exhausted).</summary>
    public int ExhaustPile;
    /// <summary>
    /// How many cards their draw pile holds, where their piles aren't followed card by card (Draw null: a teammate's, decision #730): on screen, read from
    /// the game. Their draws take from it, their discard pile shuffled in as it runs out (SimEngine.DrawCounted). Null: not read (their draws counted alone).
    /// </summary>
    public int? DrawPileCount;
    /// <summary>How many cards their discard pile holds, beside <see cref="DrawPileCount"/> (decision #730): what a draw from an empty draw pile shuffles in.</summary>
    public int? DiscardPileCount;
    /// <summary>Cards drawn in this simulation (each drawn card's id in AutoHand).</summary>
    public int Drawn;
    /// <summary>Cards taken from your draw pile into your hand in this simulation (each one's id in AutoHand: TakenId).</summary>
    public int TakenToHand;
    /// <summary>
    /// Of those, the ones Ethereal only through a listener's keyword pass (not of their own: Hex's TryModifyKeywordsInCombat on its owner's Hexed cards),
    /// each by its facts (its type, affliction and tags, as SimReaders.CostedFacts reads them: decision #481). The pass is asked again as their turn ends
    /// (SimEngine.KeywordAdded): a card it no longer makes Ethereal (Hex removed with its caster's death, Hexed taken off) stays in hand. Never changed in
    /// place (shared between clones).
    /// </summary>
    public IReadOnlyList<SimCard> KeywordFading = Array.Empty<SimCard>();

    /// <summary>A card Ethereal only through a keyword pass joined the hand (KeywordFading).</summary>
    internal void KeywordFadingJoins(SimCard card) => KeywordFading = new List<SimCard>(KeywordFading) { card };

    /// <summary>
    /// A card Ethereal only through a keyword pass left the hand, or became Ethereal of its own (KeywordFading): the one with its type and affliction, else
    /// the first (they're one count either way); none where none is held.
    /// </summary>
    internal void KeywordFadingLeaves(SimCard? card)
    {
        if (KeywordFading.Count == 0) return;
        var at = 0;
        if (card != null)
            for (var i = 0; i < KeywordFading.Count; i++)
                if (KeywordFading[i].Type == card.Type && KeywordFading[i].Affliction == card.Affliction) { at = i; break; }
        var left = new List<SimCard>(KeywordFading.Count - 1);
        for (var i = 0; i < KeywordFading.Count; i++)
            if (i != at) left.Add(KeywordFading[i]);
        KeywordFading = left;
    }
    /// <summary>
    /// Cards in hand that act when the turn ends (CardModel.OnTurnEndInHand), in hand order: what each does is its code read
    /// (decisions #503, #505, #506: SimEngine.ActsInHandAtTurnEnd), each copy with its own fields and the value it deals (its Amount). Never changed in
    /// place (shared between clones).
    /// </summary>
    public List<TurnEndCard> TurnEndCards = new();
    /// <summary>
    /// Cards in their hand that act when they're exhausted (their own AfterCardExhausted: Drum of Battle's energy), each with its
    /// id in the hand (SimPlay.HandCard; drawn: -1000 - Drawn). A play exhausting from the hand sets them off (ExhaustFromHandAction);
    /// one played leaves the list as it leaves the hand. Never changed in place (shared between clones).
    /// </summary>
    public List<ExhaustingCard> ExhaustingInHand = new();
    /// <summary>
    /// The copies of the card classes whose own hooks act wherever a copy is (decision #549: ReadModel.FollowsCopies, Make It So's return from any pile but
    /// the hand), in their owner's hand and play piles, and those the simulation lost track of (SimCopyPile.Unknown), in the order of SimCopyPile; their draw and
    /// discard piles hold theirs as their profiles (SimDrawCard.Listens), their exhaust pile in its list (ExhaustCards, decision #746). A teammate's draw and discard piles aren't followed by card (no Draw): their copies
    /// in those and in their hand are SimCopyPile.Unfollowed (decision #553). Null: none. Never changed in place (shared between clones).
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<SimFollowedCopy>? Copies;

    // Orbs, front first.
    public List<SimOrb> Orbs = new();
    public int OrbCapacity;
    /// <summary>
    /// A character with no base orb slots: the first channel with no capacity adds a slot
    /// (OrbCmd.Channel → AddSlots 1). A Defect whose slots are all gone channels nothing.
    /// </summary>
    public bool SlotOnFirstChannel;
    /// <summary>Thunder (ThunderPower, its amount): read from its code, its AfterOrbEvoked hits each Lightning evoke's living targets again.</summary>
    [JsonIgnore] public int Thunder { get => Powers[PowerId.Thunder]; set => Set(PowerId.Thunder, value); }

    // What happens to damage reaching your HP.
    /// <summary>Tungsten Rod on the player (its code reads its HpLossReduction value: read from its code, its amount isn't read).</summary>
    [JsonIgnore] public int TungstenRod { get => Relics[RelicId.TungstenRod]; set => SetRelic(RelicId.TungstenRod, value); }

    /// <summary>Block gains so far (each sets off Juggernaut): counted for the Juggernaut tab.</summary>
    public int BlockGains;

    /// <summary>Envenom (EnvenomPower): poison on each enemy your attack gets damage through to (per hit).</summary>
    [JsonIgnore] public int Envenom { get => Powers[PowerId.Envenom]; set => Set(PowerId.Envenom, value); }
    /// <summary>Snecko Skull (relic, its amount): extra poison on every application of yours.</summary>
    [JsonIgnore] public int PoisonBonus { get => Relics[RelicId.SneckoSkull]; set => SetRelic(RelicId.SneckoSkull, value); }
    /// <summary>The Boot on the player (its code reads its DamageMinimum value: read from its code, its amount isn't read; 0 = no relic).</summary>
    [JsonIgnore] public int BootMinimum { get => Relics[RelicId.TheBoot]; set => SetRelic(RelicId.TheBoot, value); }
    /// <summary>Focus (FocusPower, its amount): read from its code, its ModifyOrbValue is in every orb value (SimOrb.Passive and Evoke).</summary>
    [JsonIgnore] public int Focus { get => Powers[PowerId.Focus]; set => Set(PowerId.Focus, value); }
    [JsonIgnore] public int Buffer { get => Powers[PowerId.Buffer]; set => Set(PowerId.Buffer, value); }
    public int OstyHp;
    /// <summary>Osty's max HP (int.MaxValue: not tracked): a heal of him stops there (CreatureCmd.Heal), a summon raises it or sets it (OstyCmd.Summon).</summary>
    public int OstyMaxHp = int.MaxValue;
    /// <summary>
    /// The player has an Osty, alive or dead (a dead Osty stays in the fight with his powers that stay: Die For You's
    /// ShouldPowerBeRemovedAfterOwnerDeath is false). False: none (none yet, or one that left the fight), so a summon adds him (OstyCmd.Summon:
    /// PlayerCmd.AddPet, Die For You).
    /// </summary>
    public bool OstyShields;
    /// <summary>
    /// Their Osty's powers, in the order applied (Die For You: he takes the powered attacks aimed at his player while he lives, read from its code,
    /// DieForYouPower.ModifyUnblockedDamageTarget): listeners at his place among the creatures (SimEngine.Listeners), his id Who.PetOf.
    /// </summary>
    public PowerSet OstyPowers { get => _ostyPowers; set => _ostyPowers = Listened(_ostyPowers, value); }
    private PowerSet _ostyPowers = PowerSet.Empty;
    /// <summary>
    /// Their pet Wuppy's HP (Wuppy relic, v0.113.0): while it lives, its Wuppy's Loyalty takes every powered attack aimed at them, whole, before
    /// their block (WuppysLoyaltyPower.ModifyPreBlockDamageTarget, read from its code). 0: none, or dead.
    /// </summary>
    public int WuppyHp;
    /// <summary>Their Wuppy's powers, in the order applied (Wuppy's Loyalty): listeners at its place among the creatures, its id Who.PetOf.</summary>
    public PowerSet WuppyPowers { get => _wuppyPowers; set => _wuppyPowers = Listened(_wuppyPowers, value); }
    private PowerSet _wuppyPowers = PowerSet.Empty;

    /// <summary>A pet's powers (its kind's set).</summary>
    public PowerSet PetPowers(PetKind kind) => kind == PetKind.Osty ? OstyPowers : WuppyPowers;

    /// <summary>A pet's HP (0: none, or dead).</summary>
    public int PetHp(PetKind kind) => kind == PetKind.Osty ? OstyHp : WuppyHp;

    /// <summary>
    /// HP (int.MaxValue: not tracked). Reaching 0 uses up what prevents death (Fairy in a Bottle, then Lizard Tail), each
    /// healing the player from 0; with none left, they die (Died). The same for every player (decision #93).
    /// </summary>
    public int Hp = int.MaxValue;
    /// <summary>Max HP (int.MaxValue: not tracked): a heal stops there (CreatureCmd.Heal).</summary>
    public int MaxHp = int.MaxValue;
    /// <summary>
    /// Fairy in a Bottle potions you hold (FairyInABottle.ShouldDie, checked before ShouldDieLate) and the HP each heals
    /// you to (30% of max HP, at least 1). Lizard Tail's ShouldDieLate is read from its code (decision #715: SimEngine.AtZero asks the listeners).
    /// </summary>
    public int Fairies, FairyHeal;
    /// <summary>
    /// The potions in their belt (Player.Potions: on screen), which a potion's use takes one from as it starts (PotionModel.RemoveBeforeUse) and
    /// Belt Buckle's code counts (decision #313), and a procure adds one to while there's room (decision #362).
    /// </summary>
    public int Potions;
    /// <summary>The slots in their belt (Player.MaxPotionCount: on screen): a potion procured with every one full goes nowhere (PotionCmd.TryToProcure).</summary>
    public int PotionSlots;

    // ---- results, for every player (decision #93: one engine; yours are read through SimState too: Taken, Died...)
    /// <summary>HP lost (after block and the HP-loss modifiers, overkill included), damage through block, and lost by Osty.</summary>
    public int Taken, Through, OstyTaken;
    /// <summary>The part of Taken no block could stop (Regret, Beckon, Bad Luck: an Unblockable damage, SimEngine.Lands).</summary>
    public int UnblockableTaken;
    /// <summary>Blockable damage landing on the player (before block): their Incoming Damage. Block a teammate gained.</summary>
    public int Incoming, BlockGained;
    /// <summary>Damage Wuppy took for the player (hits it redirected: never reaches them).</summary>
    public int WuppyTaken;
    /// <summary>Reached 0 HP with nothing left to prevent it.</summary>
    public bool Died;
    /// <summary>
    /// The listener whose ShouldDieLate held back a death of theirs (decision #715: Lizard Tail), null none: what kept them alive, beside the Fairy in a
    /// Bottle potions used (FairiesUsed). Incoming Damage's revive row shows its icon.
    /// </summary>
    public string? RevivedBy;
    /// <summary>
    /// The listener whose ShouldDieLate is holding back a death not told yet, and its owner (decision #715): told AfterPreventingDeath once the death is
    /// (SimEngine.HeldBackDeaths), null after.
    /// </summary>
    public string? HeldBackBy;
    public int HeldBackByOwner;
    /// <summary>Their death told to the AfterDeath listeners (SimEngine.PlayerDeaths: CreatureCmd.Kill's Hook.AfterDeath, once the damage is over).</summary>
    public bool DeathTold;
    /// <summary>
    /// Deaths Fairy in a Bottle or Lizard Tail held back that the AfterDeath listeners haven't been told yet (CreatureCmd.Kill tells each with
    /// wasRemovalPrevented true: SimEngine.PlayerDeaths), and the HP its preventer heals them to once told (its AfterPreventingDeath): until then
    /// they're at 0, as the damage's other results and their hooks find them.
    /// </summary>
    public int HeldBackDeathsToTell, HeldBackHeal;
    /// <summary>
    /// Out of the fight's hooks (Player.DeactivateHooks, as CreatureCmd.Kill puts a dead player out: their relics, cards and any power left listen
    /// no more, SimEngine.Listeners).
    /// </summary>
    public bool HooksDeactivated
    {
        get => _hooksDeactivated;
        set
        {
            if (value != _hooksDeactivated) ListenerStamp = ListenerStamps.Next();
            _hooksDeactivated = value;
        }
    }
    private bool _hooksDeactivated;

    /// <summary>
    /// The player as the board has them (decisions #564, #565): out of the fight's hooks once CreatureCmd.Kill put them out (Player.IsActiveForHooks
    /// false), and then dead and out of the fight, their death long told (decision #456's dead player: no hit lands on them while another lives,
    /// decision #459). A death Fairy in a Bottle or Lizard Tail is holding back isn't one: Hook.ShouldDie answered no before the kill, so their hooks
    /// stay on through the frames at 0 HP before the heal.
    /// </summary>
    public void ReadOnTheBoard(bool activeForHooks, bool alive)
    {
        HooksDeactivated = !activeForHooks;
        if (activeForHooks || alive) return;
        Died = true;
        DeathTold = true;
    }

    public int FairiesUsed;
    /// <summary>
    /// What gives this player another turn before the enemies act, as the players' turn is over (Hook.ShouldTakeExtraTurn: the first listener that
    /// says yes, its model's name: Pael's Eye, Extra Turn); null when none does. Set by SimEngine.ExtraTurns; the enemy turn after it is still
    /// simulated (what kills an enemy before it acts stays as it was), but what it does to this player isn't shown (decision #319).
    /// </summary>
    [JsonIgnore] public string? ExtraTurnFrom;

    // The auto-play phase (PlayerTurnPhase.AutoPostPlay: Hook.AfterAutoPostPlayPhaseEntered, before BeforeSideTurnEnd), every
    // player's. A teammate's Stampede and Simpleton pick from their hand, read as theirs (decision #80): what's shown leaves the hand out and the
    // pick follows each card it could hold (Unseen: decision #892); their piles' auto-plays are followed.
    /// <summary>
    /// Stampede: auto-plays this many random Attacks from your hand (StampedePower; 0 = none). Kept as the power, so a play that gives it (the Stampede
    /// card) sets it off at this turn's end.
    /// </summary>
    [JsonIgnore] public int Stampede { get => Powers[PowerId.Stampede]; set => Set(PowerId.Stampede, value); }
    /// <summary>Simpleton: auto-plays this many of your cheapest cards (a random one among ties; SimpletonPower; 0 = none). Kept as the power, as Stampede.</summary>
    [JsonIgnore] public int Simpleton { get => Powers[PowerId.Simpleton]; set => Set(PowerId.Simpleton, value); }
    /// <summary>Your playable cards in hand, for Stampede and Simpleton to pick from (null when you have neither, and no card in your hand gives one).</summary>
    public List<SimHandCard>? AutoHand;
    /// <summary>
    /// The cards a teammate's hand could hold as another player knows them (decision #892), which their Stampede or Simpleton picks from where the hand itself
    /// isn't followed (AutoHand null: left out of what's shown, or a card they drew joined it). Null for you, and where they have neither.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public SimUnseenCards? Unseen;
    /// <summary>
    /// The last plays their relics and powers replay as their next turn starts (decision #910: History Course's), by the question each asks; null where
    /// nothing does, and outside a projection. Never changed in place.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<SimLastPlay>? LastPlays;
    /// <summary>
    /// How each Attack in your hand would be replayed, were it auto-played as your turn ends (decision #928: Stampede's pick is then the last Attack of the
    /// turn); null where nothing replays one, and for a teammate, whose hand isn't known. Never changed in place.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<SimReplayAhead>? ReplaysAhead;
    /// <summary>
    /// A roll left their orbs or arrows apart in a projection with a play to replay (SimEngine.Certain, decision #928): the one state it goes on with holds one
    /// outcome's, which a replayed card can't ask.
    /// </summary>
    [JsonIgnore] internal bool OrbsOrArrowsApart;
    /// <summary>
    /// Your Unplayable cards in hand, by their costs (no plays), with Simpleton: Mummified Hand picks among your whole hand (SimEngine.FreeInHand), so one
    /// that costs (Beat Down, Eidolon) can take its pick from the cards AutoHand follows. Null where nothing asks it.
    /// </summary>
    public List<SimHandCard>? UnplayableHand;
    /// <summary>
    /// The hand's lists (AutoHand, UnplayableHand) may hold a card that has left your hand (decision #615): a take of yours the simulation doesn't follow card
    /// by card (SimEngine.RunLeaveHand) or a card that left as what its profile follows of it (SimEngine.LeaveHandAs) could have been a card they hold that
    /// no pick takes (Stampede's non-Attacks, an Unplayable card). The picks still take from them as before; what reads them as every card in your hand
    /// (SimEngine.KnownHand, Mummified Hand's pick among your Unplayable cards) doesn't. False again once the lists are set anew (the whole hand gone).
    /// </summary>
    public bool HandListsStale;
    /// <summary>
    /// What the board read for its cards' auto-plays of cards in their piles (decision #360: The Fool, Cho Chorus, Uproar, Beat Down, Eidolon, Knife Trap),
    /// and where such an auto-play under way is; null with none (one reference, so a copy of every other player's state stays its size).
    /// </summary>
    public SimPileAutoPlays? PileAutoPlays;
    /// <summary>The cards an auto-play off the top of their draw pile has taken and not played yet (SimEngine.AutoPlayFromDraw); null outside one.</summary>
    [JsonIgnore] internal SimTakenCards? TakenFromDraw;
    /// <summary>
    /// Their exhaust pile followed card by card (decisions #745, #746), in its order: every card there while a card on the board auto-plays cards from there
    /// (decision #360: Eidolon, Knife Trap; SimExhaustList.Whole), else only the followed copies there (decision #549; the rest by count). A copy holds its own
    /// profile too (SimExhaustedCard.Pile). Null where nothing there is followed card by card.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public SimExhaustList? ExhaustCards;
    /// <summary>
    /// I Am Invincible where the player's draw pile isn't followed by card (a teammate's, or yours unread): the card on top when it's certainly there (every
    /// card of the pile is a copy of it: the order stays hidden otherwise), as its profile with its play from there (SimDrawCard.ActsFromTop, FromPile:
    /// decision #657); null = not certain. It auto-plays from the top as their turn ends (AutoPlayFromDrawPile).
    /// </summary>
    public SimDrawCard? InvincibleTop;
    /// <summary>Cards in your draw pile then (all I Am Invincible): a play that draws them all leaves it uncertain.</summary>
    public int InvincibleDrawPile;

    // Branches share their orbs until one changes them (OwnOrbs): copying them for every candidate
    // branch, most of which merge away as duplicates, was most of a branch-heavy simulation's cost.
    private bool _orbsShared;

    /// <summary>The orbs, to change (evoke, channel, Glass and Dark passives, Focus): copied for this branch first if shared.</summary>
    public List<SimOrb> OwnOrbs()
    {
        if (_orbsShared)
        {
            var own = new List<SimOrb>(Orbs.Count);
            foreach (var orb in Orbs) own.Add(orb.Clone());
            Orbs = own;
            _orbsShared = false;
        }
        return Orbs;
    }

    /// <summary>
    /// For branch keys (SimState.Key): a player's numbers that can differ between branches of one run, the same for you and each
    /// teammate. Two branches that differ only in a player (their draws, block, HP, orbs, what fired for them) mustn't merge, or one
    /// of them takes the other's state.
    /// </summary>
    internal void Hash(ref BranchKey key)
    {
        key.Add(Block); key.Add(Hp); key.Add(MaxHp); key.Add(Taken); key.Add(Through); key.Add(OstyTaken); key.Add(UnblockableTaken); key.Add(Incoming); key.Add(BlockGained);
        key.Add(WuppyHp); key.Add(WuppyTaken); key.Add(OstyHp); key.Add(OstyMaxHp); key.Add(OstyShields ? 1 : 0); key.Add(Died ? 1 : 0); key.Add(DeathTold ? 1 : 0); key.Add(HeldBackDeathsToTell); key.Add(HeldBackHeal); key.Add(HooksDeactivated ? 1 : 0); key.Add(RevivedBy?.GetHashCode() ?? 0); key.Add(HeldBackBy?.GetHashCode() ?? 0); key.Add(HeldBackByOwner); key.Add(FairiesUsed); key.Add(Fairies); key.Add(Potions);
        key.Add(BlockGains); key.Add(Energy); key.Add(HandCount); key.Add(PlayingFromHand); key.Add(MaybeSkipped); key.Add(MayRetain); key.Add(RetainIfUpgraded); key.Add(MaybeFlushed); key.Add(Arrows); key.Add(Fading); key.Add(UpgradableAtTurnEnd); key.Add(GiveBackRead); key.Add(PilesUpgraded ? 1 : 0); key.Add(Drawn); key.Add(ExhaustPile); key.Add(TakenToHand);
        key.Add(DrawPileCount ?? -1); key.Add(DiscardPileCount ?? -1);
        key.Add(OrbCapacity); key.Add(InvincibleTop?.Key.GetHashCode() ?? 0); key.Add(InvincibleDrawPile);
        if (ExtraTurnFrom != null) key.Add(ExtraTurnFrom.GetHashCode());
        Draw?.Hash(ref key);
        key.Add(TurnEndCards.Count);
        foreach (var turnEndCard in TurnEndCards)
        {
            key.Add(turnEndCard.Card.GetHashCode()); key.Add(turnEndCard.Amount);
            // Ethereal as it acts (decision #508): by its own keywords, or a pass's (its facts).
            key.Add((turnEndCard.Ethereal ? 1 : 0) | (turnEndCard.EtherealByPasses is { } facts ? 2 + facts.GetHashCode() * 4 : 0));
            // A copy's own fields (decision #503: Regret's CardsInHand): their count (none: 0, never kept empty) and each one.
            if (turnEndCard.Fields is { } fields) fields.Hash(ref key);
            else key.Add(0);
        }
        // By what each one does, in any order (copies that act the same are the same hand, as for AutoHand). Sorted only when
        // there's an order to choose: the key is made for every copy of the state.
        // The Ethereal cards' types in any order (decision #445): a count of each type, four bits a type (a hand holds ten at most).
        // The cards Ethereal only through a keyword pass, in any order: their count, and the sum of each one's type and affliction.
        if (KeywordFading.Count > 0)
        {
            var facts = 0;
            for (var i = 0; i < KeywordFading.Count; i++) facts += 1 + (int)KeywordFading[i].Type * 16 + (int)KeywordFading[i].Affliction * 256;
            key.Add(KeywordFading.Count); key.Add(facts);
        }
        if (FadingTypes != null)
        {
            var byType = 1 << 30;
            for (var i = 0; i < FadingTypes.Count; i++) byType += 1 << (4 * (int)FadingTypes[i]);
            key.Add(byType);
        }
        key.Add(ExhaustingInHand.Count);
        if (ExhaustingInHand.Count == 1) { key.Add(ExhaustingInHand[0].Energy); key.Add(ExhaustingInHand[0].Kind); if (ExhaustingInHand[0].Replays != 0) key.Add(ExhaustingInHand[0].Replays); }
        else if (ExhaustingInHand.Count > 1) KeyOrder.HashExhausting(ExhaustingInHand, ref key);
        PileAutoPlays?.Hash(ref key);
        TakenFromDraw?.Hash(ref key);
        ExhaustCards?.Hash(ref key);
        if (Copies != null)
        {
            key.Add(Copies.Count);
            foreach (var copy in Copies) key.Add(copy.Card.Key.GetHashCode() * 8 + (int)copy.Pile);
        }
        key.Add(AutoHand?.Count ?? -1);
        // By what each card is, in any order: branches that picked identical copies hold the same hand, and merge.
        if (AutoHand != null) KeyOrder.HashHand(AutoHand, ref key);
        if (UnplayableHand != null)
        {
            key.Add(UnplayableHand.Count);
            KeyOrder.HashHand(UnplayableHand, ref key);
        }
        // Only where set, so a key without it is as it was.
        if (HandListsStale) key.Add(-615);
        Unseen?.Hash(ref key);
        HashLastPlays(ref key);
        Powers.Hash(ref key); Relics.Hash(ref key); Turn.Hash(ref key); Fight.Hash(ref key); Fields.Hash(ref key); OstyPowers.Hash(ref key); WuppyPowers.Hash(ref key);
        key.Add(Orbs.Count);
        foreach (var orb in Orbs) orb.Hash(ref key);
    }

    /// <summary>A projection's key (decision #308): what it follows of a player (their powers and relics and what they keep), not their HP, block, hand or orbs.</summary>
    internal void ForecastHash(ref BranchKey key)
    {
        key.Add(Died ? 1 : 0);
        Powers.Hash(ref key); Relics.Hash(ref key); Fields.Hash(ref key);
        Unseen?.Hash(ref key);
        HashLastPlays(ref key);
    }

    /// <summary>Which of the last plays they replay are known (SimLastPlay): each card read is the same in every branch of a run.</summary>
    private void HashLastPlays(ref BranchKey key)
    {
        if (OrbsOrArrowsApart) key.Add(-617);
        if (ReplaysAhead != null)
        {
            key.Add(-618); key.Add(ReplaysAhead.Count);
            foreach (var ahead in ReplaysAhead) key.Add(ahead.Card.Id);
        }
        if (LastPlays == null) return;
        key.Add(-616);
        foreach (var last in LastPlays) { key.Add(last.ThisTurn.Key); key.Add(last.LastTurn.Key); }
    }

    /// <summary>
    /// The player's own branch key (Hash's numbers, mixed into one), for a teammate's part of SimState.Key. <paramref name="frozen"/>: this copy is
    /// shared between branches (SimState's teammates), so nothing changes it any more (a branch that changes a teammate copies them first:
    /// SimState.MutableTeammate), and its key is kept on it, made once rather than for every copy of the state that holds it (decision #498).
    /// </summary>
    internal long KeyOf(bool frozen)
    {
        var key = new BranchKey();
        if (frozen && _frozenKey is { } kept)
        {
#if DEBUG
            // The test switch (SimState.GuardBranches): the kept key is still this copy's, nothing having changed it since.
            if (SimState.GuardBranches)
            {
                Hash(ref key);
                if (key.Value != kept) throw new InvalidOperationException("a teammate's kept key isn't its key any more: a copy shared between branches was changed (SimPlayer.KeyOf)");
            }
#endif
            return kept;
        }
        Hash(ref key);
        if (frozen) _frozenKey = key.Value;
        return key.Value;
    }

    /// <summary>The key KeyOf kept while this copy is shared; a new copy starts without it (it's changed until it's shared).</summary>
    private long? _frozenKey;

    public SimPlayer Clone()
    {
        // The hand and debuff lists never change, so they're shared; the orbs until one branch changes them.
        var player = (SimPlayer)MemberwiseClone();
        // Both now point at one list: whichever changes it first copies it (an empty one too: a channel adds to it).
        _orbsShared = true;
        player._orbsShared = true;
        player._frozenKey = null;
        return player;
    }
}

/// <summary>
/// What a board read for its cards' auto-plays of cards in a player's piles (SimPlayer.PileAutoPlays, decision #360), and the state of one under way.
/// Never changed in place (shared between copies of the state).
/// </summary>
/// <param name="Keys">
/// The auto-plays the board read the cards for (AutoPlayCardsAction.Key): each such card in the hand has its filters asked of every card where it takes
/// from, and their plays built. An auto-play of that kind the board didn't read for (a card brings it that wasn't in the hand) is unknown.
/// </param>
public sealed record SimPileAutoPlays(IReadOnlyList<string> Keys)
{
    /// <summary>A card on the board auto-plays cards from the hand (The Fool, Cho Chorus): every playable card there is followed in AutoHand.</summary>
    public bool FromHand { get; init; }
    /// <summary>The cards an auto-play of a list (AutoPlayWay.Each, Shuffled) listed as it began and hasn't played yet (SimEngine.RunAutoPlayCards); null otherwise.</summary>
    public SimListedCards? Listed { get; init; }

    internal void Hash(ref BranchKey key)
    {
        Listed?.Hash(ref key);
    }
}

/// <summary>
/// The cards an auto-play of a list (Cho Chorus' Wah and Ki cards, Eidolon's and Knife Trap's from the exhaust pile, Beat Down's Attacks from the discard
/// pile) listed as it began and hasn't played yet (SimPlayer.Listed): the hand cards by id, in order, or the pile's cards by profile (in order for a list,
/// as a set for a shuffled one), and how many it still plays.
/// </summary>
public sealed record SimListedCards(IReadOnlyList<int> HandCards, IReadOnlyList<SimDrawGroup> PileCards, int Left)
{
    internal void Hash(ref BranchKey key)
    {
        key.Add(Left);
        key.Add(HandCards.Count);
        foreach (var id in HandCards) key.Add(id);
        foreach (var group in PileCards) { key.Add(group.Card.Key.GetHashCode()); key.Add(group.Count); }
    }
}

/// <summary>
/// An auto-play from your hand in one branch: what the card is (SimHandCard.Key: copies the simulator plays the same are one pick,
/// so a branch that picked either copy is one branch) and the enemy it was aimed at (Who.None: none).
/// </summary>
public sealed record SimPick(HandCardKey Card, [property: JsonConverter(typeof(CreatureIdJson))] int Target);

/// <summary>A teammate's auto-play from their hand in one branch (decision #748): whose it is (Who.Teammate) and the pick, as yours are (SimPick).</summary>
public sealed record SimTeammatePick(int Player, SimPick Pick);

/// <summary>
/// A pick its player makes inside a play (decision #437: which card of their hand or a pile it takes, where what follows depends on it): the point it
/// was made at (the branch's key just before it, so picks made from different states are different picks), the option this branch took, and how many
/// options there were. Each option is followed as branches of its own (SimEngine.Choose) with an equal share of the branch's weight, so the shares add
/// up as a roll's would; but the pick is the player's, never a roll: a chance over them is the least and the most any way of picking gives
/// (SimOutcome.Chance), and branches of different options never merge.
/// </summary>
public readonly record struct SimChoice(long Point, int Option, int Options);

/// <summary>
/// What one option of a pick is (SimEngine.Choose), so the play audit can tell which one you made once the game shows it (decision #438): cards of
/// your hand by their ids (the copies the simulation follows alike, one option), or a card by its draw-pile profile (SimDrawCard.Key). In a pick's
/// options, null is another card: one the simulation doesn't follow.
/// </summary>
public sealed record SimChoiceOption(IReadOnlyList<int>? HandIds, string? Profile)
{
    public static SimChoiceOption InHand(IReadOnlyList<int> handIds) => new(handIds, Profile: null);
    public static SimChoiceOption OfProfile(string profile) => new(HandIds: null, profile);

    /// <summary>The card picked is this option's.</summary>
    internal bool Is(SimPickedCard card) => HandIds != null ? HandIds.Contains(card.HandId) : card.Profile != null && card.Profile == Profile;
}

/// <summary>
/// A card the game shows you picked inside a play (the play audit's, from the game's log of each choice: decision #438): its id in your hand
/// (SimAdapter.HandId) and its draw-pile profile as the board was read (null where it wasn't read: a card made during the play).
/// </summary>
public readonly record struct SimPickedCard(int HandId, string? Profile);

/// <summary>
/// A card the game shows auto-played inside a play (the play audit's, from the fight's log: decision #738), in the order it played: its id in your hand
/// (SimAdapter.HandId, what a hand card's auto-play names it by), the profiles it had where the board was read (its draw, discard or exhaust pile's, and what it
/// turns into once played: empty for a card made during the play), and the enemy it was aimed at (Who.None: no target, or one the board didn't have).
/// </summary>
public sealed record SimMadeAutoPlay(int HandId, IReadOnlyList<string> Profiles, [property: JsonConverter(typeof(CreatureIdJson))] int Target)
{
    /// <summary>The card a hand's auto-play takes (SimHandCard.Id) is this one.</summary>
    internal bool IsHandCard(int handId) => HandId == handId;

    /// <summary>The card a pile's auto-play takes (SimDrawCard.Key) is of this one's profile.</summary>
    internal bool IsPileCard(string profile) => Profiles.Contains(profile);
}

/// <summary>
/// What a hand card is to the simulator (SimHandCard.Key): its name, and a digest of everything else it holds. Two copies with one
/// key play the same in every way the simulator follows (decision #140).
/// </summary>
public readonly record struct HandCardKey(string Name, long Digest)
{
    public override string ToString() => $"{Name}:{Digest:X16}";
}

/// <summary>
/// A card that acts when it's exhausted (SimPlayer.ExhaustingInHand): which card in the hand it is, the energy it gives (Drum of
/// Battle's Energy, from its own AfterCardExhausted), its type (what a filtered exhaust looks at), and its enchantment's replays (GetEnchantedReplayCount: its
/// GeneratePlayCount starts from them, decision #534), and how many times its hook gains that energy, as read from its code (decision #536).
/// </summary>
public sealed record ExhaustingCard(int HandCard, int Energy, SimCardType Type, SimExhaustTimes Times, int Replays = 0)
{
    /// <summary>It's Ethereal by its own keywords: it's exhausted in your hand as your turn ends (decision #945).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Ethereal { get; init; }

    /// <summary>It's Ethereal only through a keyword pass the simulator runs (Hex's), by these facts: asked again as the turn ends (as TurnEndCard's).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public SimCard? EtherealByPasses { get; init; }

    /// <summary>What tells it apart in a branch's key, in one number: its type, its times, and whether it's Ethereal and by what.</summary>
    internal int Kind => (int)Type + 8 * (int)Times + (Ethereal ? 64 : 0) + (EtherealByPasses != null ? 128 : 0);
}

/// <summary>
/// How many times a card's own AfterCardExhausted gains its energy (decision #536), read from its code by the adapter (CardEnergy.ExhaustTimesOf), never
/// assumed: once; once for each play its own GeneratePlayCount gives as it's exhausted (Drum of Battle's); or a shape not read, which makes the
/// exhaust's energy unknown (Unread, the default: a card carrying energy without a read shape is unknown, never a guess).
/// </summary>
public enum SimExhaustTimes { Unread, Once, PlayCount }

/// <summary>A card in your hand that Stampede or Simpleton could auto-play.</summary>
public sealed class SimHandCard
{
    /// <summary>Which card (SimPlay.HandCard of its own play, so playing it takes it out of the hand).</summary>
    public int Id;
    /// <summary>
    /// What the card is to the simulator: its name and a digest of everything else it holds (its cost, whether it's an attack, every
    /// play and action), apart from which card it is (Id, and its plays' HandCard). Copies with one key play the same in every way the
    /// simulator follows, so picking either is one branch (decision #140), and the check matches the game's pick by it. Read once
    /// (a hand card isn't changed once built).
    /// </summary>
    [JsonIgnore]
    public HandCardKey Key => (_key ??= new(ContentKey())).Value;
    private Kept<HandCardKey>? _key;

    private HandCardKey ContentKey()
    {
        var content = JsonSerializer.SerializeToNode(this, SimJson.KeyOptions)!.AsObject();
        content.Remove(nameof(Id));
        foreach (var play in content[nameof(Plays)]!.AsArray())
            if (Id != 0 && play![nameof(SimPlay.HandCard)]!.GetValue<int>() == Id) play[nameof(SimPlay.HandCard)] = "this card"; // played from your hand as itself (not 0: none)
        var digest = System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(content.ToJsonString()));
        return new HandCardKey(Name, BitConverter.ToInt64(digest, startIndex: 0));
    }

    /// <summary>Another copy of this card in your hand (one drawn): its own id, the same plays, so the same key.</summary>
    /// <remarks>Its own plays become the copy's (SimPlay.HandCard): played, it's the copy that leaves your hand.</remarks>
    public SimHandCard CopyWithId(int id) => new()
    {
        Id = id, Name = Name, IsAttack = IsAttack, Cost = Cost, LocalCost = LocalCost, LocalStarCost = LocalStarCost, CostUnknown = CostUnknown, RolledCosts = RolledCosts, CostsBeforeModifiers = CostsBeforeModifiers, Card = Card, AutoPlayedBy = AutoPlayedBy, Upgraded = Upgraded?.CopyWithId(id), _key = new(Key),
        Plays = Id == 0 ? Plays : Plays.Select(play => play.HandCard == Id ? play.AsHandCard(id) : play).ToList(),
    };

    /// <summary>
    /// This card with <paramref name="added"/> more replays (its BaseReplayCount raised by another card's play or a potion's use: AddReplaysAction, decision
    /// #434): each of its plays plays that many times more, the rest the same (its key its own).
    /// </summary>
    public SimHandCard WithReplays(int added) => new()
    {
        Id = Id, Name = Name, IsAttack = IsAttack, Cost = Cost, LocalCost = LocalCost, LocalStarCost = LocalStarCost, CostUnknown = CostUnknown, RolledCosts = RolledCosts,
        CostsBeforeModifiers = CostsBeforeModifiers, Card = Card, AutoPlayedBy = AutoPlayedBy, Upgraded = Upgraded?.WithReplays(added), Plays = Plays.Select(play => play.WithPlays(play.Plays + added)).ToList(),
    };

    /// <summary>This card with <paramref name="affliction"/> put on it (SimEngine.AfflictDrawnCard, decision #891): its cost's facts and each of its plays the afflicted card's.</summary>
    public SimHandCard WithAffliction(SimAffliction affliction) => new()
    {
        Id = Id, Name = Name, IsAttack = IsAttack, Cost = Cost, LocalCost = LocalCost, LocalStarCost = LocalStarCost, CostUnknown = CostUnknown, RolledCosts = RolledCosts,
        CostsBeforeModifiers = CostsBeforeModifiers, Card = Card is { } card ? card with { Affliction = affliction } : null, AutoPlayedBy = AutoPlayedBy,
        Upgraded = Upgraded?.WithAffliction(affliction), Plays = Plays.Select(play => play.WithAffliction(affliction)).ToList(),
    };

    /// <summary>
    /// This card made free this turn (CardModel.SetToFreeThisTurn: EnergyCost.SetThisTurnOrUntilPlayed(0), a local modifier of 0 after its others, and
    /// SetStarCostThisTurn(0)): its cost before global modifiers 0 and its star cost 0 (one with no star cost keeps none: CurrentStarCost), the listeners'
    /// passes still on them (SimEngine.HandCost, HandStarCost), its base costs as they were (CostsBeforeModifiers), the rest the same (its key its own).
    /// </summary>
    public SimHandCard FreeCopy() => new() { Id = Id, Name = Name, IsAttack = IsAttack, Cost = 0, LocalCost = LocalCost == null ? null : 0, LocalStarCost = LocalStarCost == null ? null : 0,
        CostsBeforeModifiers = CostsBeforeModifiers, Card = Card,
        AutoPlayedBy = AutoPlayedBy, Upgraded = Upgraded?.FreeCopy(), Plays = Plays };

    /// <summary>
    /// This card with its cost before global modifiers <paramref name="localCost"/> (a play's cost change on it: ChangeCostsAction, decision #435), the
    /// rest the same. Its upgraded copy isn't kept (an upgrade lowers a set cost above its new base: CardEnergyCost.UpgradeBy), so an upgrade of it later
    /// is one the simulation doesn't read (SimEngine.UpgradeInHand).
    /// </summary>
    public SimHandCard WithLocalCost(int localCost) => new()
    {
        Id = Id, Name = Name, IsAttack = IsAttack, Cost = localCost, LocalCost = localCost, LocalStarCost = LocalStarCost, CostsBeforeModifiers = CostsBeforeModifiers, Card = Card,
        AutoPlayedBy = AutoPlayedBy, Plays = Plays,
    };

    public string Name = "";
    public bool IsAttack;
    /// <summary>Its cost as the game showed it when read (GetResolved; X costs: XCost, as SimpletonPower orders them).</summary>
    public int Cost;

    /// <summary>
    /// An X cost's place among costs: after every other, the key SimpletonPower's GroupBy gives an X cost (999999999), which the hook reader reads from
    /// its key lambda's own code (decision #756: HookReader's CostXLast).
    /// </summary>
    public const int XCost = 999999999;
    /// <summary>
    /// Its cost before global modifiers (CardEnergyCost.GetWithModifiers(CostModifiers.Local): its own modifiers, a free copy's 0), from which
    /// SimEngine.HandCost works out its live cost through the listeners' passes; null for an X cost, or a card read before the rule (an old
    /// replay case: Cost stands).
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? LocalCost;
    /// <summary>
    /// Its star cost before the listeners' pass (CardModel.CurrentStarCost: its own temporary costs, a free copy's 0), from which SimEngine.HandStarCost
    /// works out its live star cost through every listener's TryModifyStarCost (Hook.ModifyStarCost); null when it costs no stars (no star cost, or X
    /// stars: CostsEnergyOrStars counts neither), or for a card read before the rule.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? LocalStarCost;
    /// <summary>
    /// Why its cost before global modifiers (LocalCost) isn't one you know, or null where it is (decision #531): a cost the game masks as 0 (a free power,
    /// Brilliant Scarf's free card) that a roll could have changed unseen (Procs/FreeCards.CostHidden). LocalCost holds what the game has, read only where
    /// the passes give the same at any cost (SimEngine.HandCost: a mask still on), else unknown; a change that sets it (free, a number) makes it known.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? CostUnknown;
    /// <summary>
    /// Its cost before global modifiers under each equally likely outcome of a roll not yet read (decision #533: Snecko Oil's SetThisTurnOrUntilPlayed of
    /// Rng.CombatEnergyCosts.NextInt(4), the roll's last modifier, then any change after it), or null where it's LocalCost. Rolled where something reads
    /// it (SimEngine.Cheapest's exact chance per card, a read whose passes give each the same), each card's apart from the others'.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int[]? RolledCosts;

    /// <summary>
    /// This card with its cost before global modifiers one of <paramref name="costs"/>, each as likely (a roll: decision #533; one of them: that cost),
    /// the rest the same. Its upgraded copy isn't kept, as WithLocalCost's isn't.
    /// </summary>
    public SimHandCard WithRolledCosts(int[] costs) => new()
    {
        Id = Id, Name = Name, IsAttack = IsAttack, Cost = costs[0], LocalCost = costs[0], LocalStarCost = LocalStarCost, RolledCosts = costs.Length > 1 ? costs : null,
        CostsBeforeModifiers = CostsBeforeModifiers, Card = Card, AutoPlayedBy = AutoPlayedBy, Plays = Plays,
    };

    /// <summary>
    /// This rolled card once a read has made its roll depend on the others' (decision #533: a pick of the cheapest among rolled cards): its cost unknown
    /// from here with <paramref name="why"/>, wherever a later read's passes don't give every cost the same.
    /// </summary>
    public SimHandCard WithRollUnknown(string why) => new()
    {
        Id = Id, Name = Name, IsAttack = IsAttack, Cost = Cost, LocalCost = LocalCost, LocalStarCost = LocalStarCost, CostUnknown = why,
        CostsBeforeModifiers = CostsBeforeModifiers, Card = Card, AutoPlayedBy = AutoPlayedBy, Plays = Plays,
    };
    /// <summary>
    /// Its cost before any modifier (CardEnergyCost.GetWithModifiers(CostModifiers.None): its base, a free copy's too) or its base star cost (BaseStarCost)
    /// is above 0: Mummified Hand's pick looks among these first (SimEngine.FreeInHand). Null for a card read before the rule (counted as one).
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? CostsBeforeModifiers;
    /// <summary>What the cost hooks test of it (its class, type, Ethereal, affliction: SimCostedCard), with LocalCost.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public SimCard? Card;
    /// <summary>
    /// Its play when auto-played: one per hittable enemy for a card aimed at one (CardCmd.AutoPlay picks a random
    /// target), else one. Empty: its play can't be simulated (it changes the hand: draws, generates); nothing is
    /// predicted past it.
    /// </summary>
    public List<SimPlay> Plays = new();
    /// <summary>
    /// The auto-plays of hand cards whose filter lets it through (AutoPlayCardsAction.Key; the key and "?" when the filter can't be asked of it), while a
    /// card on the board auto-plays cards from your hand (decision #360: The Fool, Cho Chorus); null otherwise.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<string>? AutoPlayedBy;
    /// <summary>
    /// The card once upgraded (its upgraded copy, read at the board while a card of yours upgrades every card of your hand: decision #363), its own id; null
    /// when that isn't read (an upgrade of it then makes the auto-plays from your hand unknown).
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public SimHandCard? Upgraded;
}

/// <summary>One branch of the simulation: the state plus what happened so far.</summary>
public sealed class SimState
{
    /// <summary>The reason a state or play built from a member the game couldn't give is unknown (Sts2State.ReadScope).</summary>
    public static string Unread(string member) => $"the game's {member} couldn't be read (a game update?): what's built from it is a guess";

    /// <summary>You: your own player (every other player is in <see cref="Teammates"/>; any player by id: <see cref="Player"/>).</summary>
    [JsonPropertyName("P")] // the name reports and replay cases hold it under
    public SimPlayer You = new();
    public List<SimEnemy> Enemies = new();

    /// <summary>Keep the display logs (Incoming Damage's own run). Off for card simulations: faster.</summary>
    public bool Log;

    // ---- results (per branch). Yours are on your SimPlayer like every player's (decision #93); these read them.
    [JsonIgnore] public int Taken { get => You.Taken; set => You.Taken = value; }
    /// <summary>The part of Taken that no block could stop (Regret, Beckon, Bad Luck: an Unblockable damage, SimEngine.Lands), after the HP-loss modifiers.</summary>
    [JsonIgnore] public int UnblockableTaken { get => You.UnblockableTaken; set => You.UnblockableTaken = value; }
    /// <summary>You reach 0 HP with nothing left to prevent death (your HP tracked: SimPlayer.Hp).</summary>
    [JsonIgnore] public bool Died { get => You.Died; set => You.Died = value; }
    /// <summary>An auto-play at the end of your turn couldn't be simulated in this branch (Stampede or Simpleton picked a card that changes your hand): later auto-plays aren't either.</summary>
    public bool AutoPlaysUnknown;
    /// <summary>
    /// Something in this branch the simulator doesn't model yet (decision #92, rule 2): why, or null. Such a branch counts as unknown
    /// in every chance and guarantee (a range and a ?), and the reason is counted by the audits as a gap to model.
    /// </summary>
    public string? Unmodelled;

    /// <summary>
    /// What the enemies' side's turn end did in this branch that the simulator doesn't model (decision #302): why, or null. The state after that
    /// turn's end is unknown for it; what a prediction reads through the enemy turn (its hits, the kills and deaths before it, your turn's end)
    /// isn't, so it's kept apart from <see cref="Unmodelled"/>, which a branch unknown before then still carries.
    /// </summary>
    public string? UnmodelledAtTheirTurnEnd;

    /// <summary>
    /// A count of the fight's log a calculated value asked as it ran that this branch couldn't follow (decision #675: an earlier event of the prediction the
    /// ledger can't count, a card made whose class isn't read, a stars gain whose amount isn't read), so the value was the board's number (LoggedAmount.More):
    /// what, or null. Diagnostics only: nothing shown reads it (whether a <c>?</c> shows there is the owner's call); the audits count it. Not in the branch
    /// key, so a merge keeps either branch's (SimState.MergeResults).
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? BoardCountUsed;

    /// <summary>
    /// Why a hand card's live cost isn't known in this simulation (decision #334): a listener of the game's cost passes on the board whose pass the
    /// simulator doesn't run (a class not read whole), its energy passes or its star cost pass, or null. A read of a
    /// cost (SimEngine.HandCost, HandStarCost) is unknown then, and so is the branch that asks it (Unmodelled). Also set part-way, where a card's own hook
    /// the engine doesn't run changes card costs (decision #515: Midnight's as a card is exhausted): in the branch key.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? CostsUnknown;

    /// <summary>The enemies' turn's end is running on a branch known until then: an unknown it meets is <see cref="UnmodelledAtTheirTurnEnd"/>'s.</summary>
    [JsonIgnore] internal bool TheirTurnEndKeptApart;
    /// <summary>
    /// The cards a draw gave, while a card that acts on them draws (SimEngine.RunDrawnCard, decision #118); null otherwise. Set
    /// and cleared inside one step; in the key while set, as a set (decision #120): branches that drew the same cards in another
    /// order merge between its draws, ones that drew different cards don't.
    /// </summary>
    internal List<(SimDrawCard Card, int Id)>? DrawRecord;

    /// <summary>The id a card in DrawRecord takes once it played itself as it was drawn (Hellraiser's Strike), out of your hand: the shuffles made by then
    /// (0 and up; a card in your hand from a draw has an id under -1000), so a later one is told.</summary>
    internal static int PlayedAsDrawn(int shuffles) => shuffles;

    /// <summary>Whether a DrawRecord id is a card's that played itself as it was drawn.</summary>
    internal static bool WasPlayedAsDrawn(int id) => id >= 0;
    /// <summary>
    /// What the play's draw gave, for its chance tab (decision #119): Escape Plan 1 when it drew a Skill (else 0), Pillage the Attacks
    /// it drew, Scrape the cards it drew that cost 0. -1: no such draw. Part of the key, so the outcomes keep it apart.
    /// </summary>
    public int DrawnTally = -1;
    /// <summary>
    /// Cards auto-played at the end of your turn in this branch (Stampede, Simpleton, I Am Invincible, Howl from Beyond): each that plays, as the game's log
    /// records a card play (CombatHistory.CardPlayStarted, OnPlayWrapper's). One the game won't play (Unplayable, refused, nothing to aim at) isn't one
    /// (decision #823).
    /// </summary>
    public int AutoPlayed;
    /// <summary>
    /// Your auto-plays from your hand in this branch (Stampede, Simpleton), in order: the card and the enemy it was aimed at (-1:
    /// none). The forecast check keeps the branches whose picks are the ones the game made (decision #86). Never changed in place
    /// (shared between clones).
    /// </summary>
    public List<SimPick> AutoPicks = new();
    /// <summary>
    /// Your teammates' auto-plays from their hands in this branch (their Stampede's, Simpleton's), in order (decision #748): the forecast check and the
    /// projection keep the branches whose picks are the ones the game made, as with yours. Only a hand read for it makes one (teammates' hands are
    /// left out of what's shown unless counted: decision #25). Never changed in place (shared between clones).
    /// </summary>
    public List<SimTeammatePick> TeammateAutoPicks = new();
    /// <summary>
    /// The picks made in this branch so far, in the order they were made (SimChoice, decision #437): empty where none was (a chance over the branches is
    /// then a roll's). Part of the key, so branches of different options never merge. Never changed in place (shared between clones).
    /// </summary>
    [JsonIgnore] public IReadOnlyList<SimChoice> Choices = Array.Empty<SimChoice>();
    /// <summary>
    /// The picks the game shows you made inside the play, each the cards one choice took, in the order they were made: the play audit's (decision #438),
    /// null in every prediction shown. Where they're known, a pick follows only the options they match (SimEngine.Choose), so the outcome is the play
    /// as you picked it. Never changed in place (shared between clones).
    /// </summary>
    [JsonIgnore] public IReadOnlyList<IReadOnlyList<SimPickedCard>>? MadePicks { get => _board.MadePicks; set => BoardToChange().MadePicks = value; }
    /// <summary>
    /// How the playing player's hand changed during this card play, by profile, in order: a card that joined it from their piles (Count 1) or that a pick
    /// put on top of their draw pile (Count -1). Kept while the card play has a pick from that hand onto their draw pile's top (decisions #439, #440:
    /// Glimmer, Thinking Ahead and Photon Cut draw first; a replay's later pick finds the cards the earlier ones put back gone), from its first play to its
    /// end, a card play inside it (an auto-play) adding to it; null otherwise. Never changed in place (shared between clones). The play in progress's
    /// (<see cref="PlayInProgress"/>).
    /// </summary>
    [JsonIgnore] public IReadOnlyList<SimDrawGroup>? PlayHandChanges
    {
        get => _play?.HandChanges;
        set { if (value != null || _play != null) PlayToChange().HandChanges = value; }
    }
    /// <summary>The serial of the card play that keeps PlayHandChanges (SimCardPlay.Serial): only its own end clears them. The play in progress's.</summary>
    [JsonIgnore] public int PlayHandChangesBy
    {
        get => _play?.HandChangesBy ?? 0;
        set { if (value != 0 || _play != null) PlayToChange().HandChangesBy = value; }
    }
    /// <summary>How far this branch's picks have matched MadePicks: the choice its last option was found in, and that choice's cards matched (a bit each).</summary>
    [JsonIgnore] public int MadePickAt;
    [JsonIgnore] public long MadePickUsed;
    /// <summary>
    /// The cards the game shows auto-played inside the play, in order: the play audit's (decision #738), null in every prediction shown. Where they're
    /// known, an auto-play inside the play follows only the branches that play the card the game played next, at its target (SimEngine.HeldPlays), and
    /// a branch that played fewer is left out as the play ends (SimEngine.AutoPlaysHeldToTheEnd), so the outcome is the play as its auto-plays went. Null
    /// again from the play's end on: the end of the turn's auto-plays are the forecast check's. Never changed in place (shared between clones).
    /// </summary>
    [JsonIgnore] public IReadOnlyList<SimMadeAutoPlay>? MadeAutoPlays;
    /// <summary>How many of MadeAutoPlays this branch has played so far (-1: it played one the game didn't, decision #738): in the key while they're held, so branches that played differently stay apart.</summary>
    [JsonIgnore] public int MadeAutoPlayAt;
    /// <summary>
    /// HP loss of yours during the play so far: times some got past your block to the HP-loss modifiers (Tungsten Rod
    /// flashes when it takes 1 off), times you lost HP (UnblockedDamage > 0: Self-Forming Clay, Emotion Chip, Centennial
    /// Puzzle, Demon Tongue, Inferno, Rupture), and the HP lost (Red Skull). Not in the branch key: merged as the smallest.
    /// </summary>
    public int PlayHpReached, PlayHpLosses, PlayHpLost;
    /// <summary>
    /// What fired during the play (the play log, docs/SIMULATOR.md): source name → times (Amount) and the damage or block it
    /// caused (Data). Fired is the smallest over branches merged into this one (it happens in every one of them); FiredAny
    /// the largest (in some). Not in the branch key.
    /// </summary>
    public PlayLog Fired = PlayLog.Empty, FiredAny = PlayLog.Empty;
    /// <summary>
    /// Where read models' code called its own Flash() (decision #199, FlashStep), under the play log's names: times flashed, smallest over
    /// merged branches (Flashed) and largest (FlashedAny), as Fired. The play check holds a read model to the game's flashes from this; the
    /// tabs read Fired, so a model that acts without flashing keeps its tab. Not in the branch key.
    /// </summary>
    public PlayLog Flashed = PlayLog.Empty, FlashedAny = PlayLog.Empty;
    /// <summary>
    /// The powers that landed on any creature in this run so far (decision #859: PowerCmd.Apply's History.PowerReceived, SimEngine.ApplyPower), by class
    /// name: what a play changed though the board after it doesn't show it, as a power that landed and went in the play (Impaled on a target Explosive
    /// Arrows then kills: its AfterDeath takes it off). Read for SimOutcome.PlayPowersChanged. Not in the branch key: merged as the union (in some branch).
    /// </summary>
    [JsonIgnore] public IReadOnlyList<string> PowersLanded = Array.Empty<string>();
    /// <summary>What kept you alive this turn: Fairy in a Bottle potions used, and the listener whose ShouldDieLate held your death back (Lizard Tail).</summary>
    [JsonIgnore] public int FairiesUsed { get => You.FairiesUsed; set => You.FairiesUsed = value; }
    [JsonIgnore] public string? RevivedBy { get => You.RevivedBy; set => You.RevivedBy = value; }

    /// <summary>Damage your pet Wuppy took for you (enemy attacks it redirected).</summary>
    [JsonIgnore] public int WuppyTaken { get => You.WuppyTaken; set => You.WuppyTaken = value; }
    [JsonIgnore] public int OstyTaken { get => You.OstyTaken; set => You.OstyTaken = value; }
    [JsonIgnore] public int DamageThrough { get => You.Through; set => You.Through = value; }
    public int SkippedPoisoned;
    public int SkippedEndOfTurn;
    public int CancelledHits;
    /// <summary>Block you have when the enemy turn starts.</summary>
    public int BlockAtEnemyTurn;
    /// <summary>
    /// Where an extra turn comes before the enemies act (SimPlayer.ExtraTurnFrom, some player's): the HP each player and their Osty had lost as the players'
    /// turn was over, you first, then your teammates in order. The enemy turn simulated after it isn't what comes next, so the forecast check holds these
    /// (decision #912). Null where none comes.
    /// </summary>
    [JsonIgnore] public IReadOnlyList<(int Taken, int OstyTaken)>? TakenBeforeExtraTurn;
    /// <summary>
    /// The payouts whose condition held where their hook ran (ModelSpec.Payouts decided where they're paid: Parrying Shield's damage as your turn
    /// ends, decision #239), each under its source's log key (SimKeys.Logged): what a tab judged on how the turn ends compares with ending it now.
    /// </summary>
    public NamedCounts Payouts = NamedCounts.Empty;

    /// <summary>
    /// The powers whose SkipNextDurationTick is set (PowerModel: their next PowerCmd.TickDownDuration is skipped, and the skip spent), each under
    /// SimKeys.Owned(power, creature): a debuff new on a creature of the players' side, as PowerCmd.Apply lands it during the enemies' turn (on main's
    /// code, any time: BranchRules.DebuffTickSkippedOnTheEnemiesTurnOnly), read from the game's powers by the adapter. What a player knows: the debuff
    /// came this enemy turn.
    /// </summary>
    public NamedCounts TickSkips = NamedCounts.Empty;
    public List<(string Name, int Amount)> EndOfTurnBlock = new();
    public List<(string Name, int Amount)> Blockable = new();
    public List<(string Name, int Amount)> Unblockable = new();
    public List<(string Name, int Amount)> EndOfTurnDamage = new();

    /// <summary>The enemy with this id, or null. A loop rather than a query: it's asked many times a step, and a query's closure is made each time.</summary>
    public SimEnemy? Enemy(int id)
    {
        foreach (var enemy in Enemies) if (enemy.Id == id) return enemy;
        return null;
    }

    /// <summary>
    /// The enemy with this id, to change (decision #545), or null: one shared between copies of the state (SimEnemy.Shared) is copied for this state
    /// first and the copy put in its place. Every change to an enemy goes through here or MutableEnemyAt, taken from the state being changed where the
    /// change is made: a reference read before it (Enemy, Enemies), or before a branch, may be the shared one, or the one a copy replaced.
    /// </summary>
    public SimEnemy? MutableEnemy(int id)
    {
        var enemies = Enemies;
        for (var i = 0; i < enemies.Count; i++) if (enemies[i].Id == id) return MutableEnemyAt(i);
        return null;
    }

    /// <summary>
    /// The enemy at this place in Enemies, to change (MutableEnemy). A shared one is copied and the copy put in its place (one state fewer holds the
    /// shared one: SimEnemy.Released, so the last state holding it changes it in place), without changing the list's version, so a loop over
    /// Enemies that changes one goes on (over the copy from there; the loop's variable is still the one it replaced). Under the test switch
    /// (GuardBranches) every call inside a run puts a copy in its place, and one that was this state's own is retired (SimEnemy.Retire): a reference read
    /// before the change fails as it's used, as it would be stale had a branch shared it. Outside a run nothing is shared, so nothing is stale.
    /// </summary>
    public SimEnemy MutableEnemyAt(int index)
    {
        var enemy = Enemies[index];
#if DEBUG
        if (GuardBranches && SharesEnemies)
        {
            var own = enemy.Clone();
            CollectionsMarshal.AsSpan(Enemies)[index] = own;
            if (enemy.Shared) enemy.Released();
            else enemy.Retire();
            return own;
        }
#endif
        if (!enemy.Shared) return enemy;
        enemy.Released();
        var copy = enemy.Clone();
        CollectionsMarshal.AsSpan(Enemies)[index] = copy;
        return copy;
    }

    [JsonIgnore]
    public IEnumerable<SimEnemy> Targetable => Enemies.Where(enemy => enemy.Hittable && enemy.Alive);

    /// <summary>
    /// The state as JSON, for reports: a report's start state can be dropped into
    /// tests/SpireQoL.Sim.Tests/Cases to replay it offline (see docs/DEVELOPMENT.md).
    /// </summary>
    public string ToJson() => JsonSerializer.Serialize(this, SimJson.Options);

    public static SimState FromJson(string json) => JsonSerializer.Deserialize<SimState>(json, SimJson.Options)!;

    /// <summary>
    /// Fingerprint of everything in the state (every field, as its JSON holds it: SimFingerprint), for caching simulations
    /// between frames. Unlike Key (branch merging), it changes when anything the simulation reads
    /// changes: intents, powers, relic values, hand cards.
    /// </summary>
    public long FullKey() => SimFingerprint.Of(this, SimFingerprint.Options);

    /// <summary>
    /// This branch's share of the rolls (1 at the start): each random target is equally likely, so a
    /// split divides it evenly, and identical branches merged together add theirs. For chances.
    /// </summary>
    public double Weight = 1;

    /// <summary>
    /// Other players in multiplayer, from what's on screen (orbs, powers, relics): only their effects on
    /// enemies at end of turn count; their block protects them, and their hand isn't known.
    /// </summary>
    public List<SimPlayer> Teammates = new();

    /// <summary>How many teammates come before you in player order (their orbs fire before yours).</summary>
    public int TeammatesBeforeMe { get => _board.TeammatesBeforeMe; set { if (value != _board.TeammatesBeforeMe) BoardToChange().TeammatesBeforeMe = value; } }

    // Branches share their teammates until one changes them (Glass and Dark passives, Consuming
    // Shadow): copying them on every branch made multiplayer fights slow.
    private bool _teammatesShared;

    /// <summary>
    /// The values of relics and powers (their DynamicVars), read from the game: "owner:Name:Var" → value. Shared by every branch
    /// and never changed; models read them with SimEngine.Var.
    /// </summary>
    public Dictionary<string, int> Vars { get => _board.Vars; set => BoardToChange().Vars = value; }

    /// <summary>
    /// The values among Vars that aren't whole numbers (Vulnerable's DamageIncrease 1.5, Colossus' DamageDecrease 0.5), as the game has them:
    /// Vars holds their whole part. Shared by every branch and never changed; read models read them with SimEngine.VarValue.
    /// </summary>
    public Dictionary<string, decimal> Fractions { get => _board.Fractions; set => BoardToChange().Fractions = value; }

    /// <summary>The rules the running game does main's way (decision #169); None: beta's. Read once from the game, never changed.</summary>
    [JsonConverter(typeof(MainRuleJson))]
    public MainRule MainRules { get => _board.MainRules; set { if (value != _board.MainRules) BoardToChange().MainRules = value; } }

    /// <summary>
    /// The fight's multiplayer scaling (MultiplayerScalingModel.GetMultiplayerScaling(encounter, act), the game's own math, read by the adapter):
    /// what PowerModel's GetScaledAmountForMultiplayer multiplies by (decision #234). Kept among the shared values that aren't whole numbers
    /// (Fractions, under its own key), so a branch's copy holds nothing more; set once as the state is built, never changed. Null: not read (a
    /// power it would scale makes the simulation unknown).
    /// </summary>
    [JsonIgnore] public decimal? EncounterScaling
    {
        get => Fractions.TryGetValue(EncounterScalingKey, out var scaling) ? scaling : null;
        set
        {
            if (value is { } scaling) Fractions[EncounterScalingKey] = scaling;
            else Fractions.Remove(EncounterScalingKey);
        }
    }

    /// <summary>EncounterScaling's key among Fractions (no model's value has it: theirs are "owner:Model:key").</summary>
    private const string EncounterScalingKey = "fight:EncounterScaling";

    /// <summary>
    /// The players' turn number this turn (PlayerCombatState.TurnNumber: 1 on the fight's first), read from the game. Constant: a simulation
    /// never reaches the players' next turn.
    /// </summary>
    public int TurnNumber { get => _board.TurnNumber; set { if (value != _board.TurnNumber) BoardToChange().TurnNumber = value; } }
    /// <summary>
    /// The encounter's slots (EncounterModel.Slots' count: decision #411, what SimCounted.FreeSlots counts against); null where not read, or once a
    /// creature joined the simulation whose slot isn't read.
    /// </summary>
    public int? EncounterSlots { get => _board.EncounterSlots; set { if (value != _board.EncounterSlots) BoardToChange().EncounterSlots = value; } }
    /// <summary>
    /// The fight's round (CombatState.RoundNumber: 1 on its first, one more as each round's players' turn starts, not for an extra turn), read from
    /// the game. Constant: a simulation never reaches the players' next turn.
    /// </summary>
    public int RoundNumber { get => _board.RoundNumber; set { if (value != _board.RoundNumber) BoardToChange().RoundNumber = value; } }
    /// <summary>
    /// Each teammate's own turn number, in Teammates' order, where one's isn't yours (decision #927: an extra turn raises only the numbers of the players
    /// taking it, so from then on they differ); null: every one's is yours (TurnNumber).
    /// </summary>
    public int[]? TeammateTurnNumbers { get => _board.TeammateTurnNumbers; set { if (value != _board.TeammateTurnNumbers) BoardToChange().TeammateTurnNumbers = value; } }
    /// <summary>A creature's owner's turn number (PlayerCombatState.TurnNumber): a teammate's own where it differs, else yours.</summary>
    public int TurnNumberOf(int owner)
    {
        var numbers = TeammateTurnNumbers;
        if (numbers == null || owner == Who.You) return TurnNumber;
        for (var i = 0; i < numbers.Length; i++) if (Who.Teammate(i) == owner) return numbers[i];
        return TurnNumber;
    }
    /// <summary>
    /// The run is on the Dread ascension (AscensionHelper.IsDread, read from the game: beta only, decision #163), which a monster's code asks (Ceremonial
    /// Beast's RitualAmount, as Plow stuns it: decision #275). A player knows it. Constant in a simulation.
    /// </summary>
    public bool Dread;
    /// <summary>
    /// A dead enemy still in the fight holds it open (read from the game: Hook.ShouldStopCombatFromEnding asked of the dead creatures' powers and
    /// monsters, which IterateHookListeners still has: the Test Subject's Adaptable as it waits to respawn). The fight doesn't end while it's dead,
    /// whoever else dies (CombatManager.IsCombatEnding). Constant in a simulation.
    /// </summary>
    public bool HeldOpenByTheDead;
    /// <summary>
    /// A power its own hook took off its owner (PowerCmd.Remove(this)) and the amount it had: the game's instance keeps its Amount once it's off
    /// (PowerModel.RemoveInternal), so the rest of that hook reads it (TemporaryStrengthPower.AfterSideTurnEnd removes itself, then gives back
    /// -Sign * base.Amount: decision #400). An instanced power's copy keeps its values too (Monologue's -StrengthApplied, decision #921). The engine's scratch: set by the removal, read only while the power is off, cleared as the hook's steps end.
    /// </summary>
    public RemovedPower? RemovedByItsHook;
    /// <summary>
    /// An enemy's hit is landing on every living player in turn (one CreatureCmd.Damage of them all): the players it kills, a death held back
    /// among them, are taken once every result is in (CreatureCmd.Kill after the results loop: the caller's SimEngine.PlayerDeaths), not as each
    /// player's damage ends. The engine's scratch: set and cleared around the hit.
    /// </summary>
    public bool PlayersHitTogether;
    /// <summary>
    /// The players a damage still running killed (or whose death it brought and something holds back), a bit each (<see cref="DeathBit"/>): taken
    /// once that damage is over (CreatureCmd.Kill after its results loop), so a damage it sets off meanwhile (Thorns hitting back, a death's) tells
    /// its own kills as it ends and leaves these for it. The engine's scratch: set and cleared around the damage.
    /// </summary>
    [JsonIgnore] internal int DeathsAwaitingTheirDamage;
    /// <summary>The bit of a player in <see cref="DeathsAwaitingTheirDamage"/>: you the first, teammate k the k+2nd.</summary>
    internal static int DeathBit(int player) => 1 << (-1 - player);
    /// <summary>
    /// How many damages on enemies are running their results' hooks now, one inside another (CreatureCmd.Damage's results loop): an enemy one of them
    /// killed (SimEnemy.KilledInDamage) dies as that damage ends, after the kills of a damage it set off (SimEngine.AllyDeaths skips it till then), as
    /// a player's death waits for its damage (<see cref="DeathsAwaitingTheirDamage"/>). The engine's scratch: raised and lowered around the damage.
    /// </summary>
    [JsonIgnore] internal int DamagesRunning;
    /// <summary>
    /// Where the enemies' turn is (SimEngine.EnemyTurn): the place in its list of who acts of the next enemy to move, once what a move set off (a
    /// death's creatures, its card events) has run, or -1 outside it. In the key while set: a branch that stopped for that stays apart from one
    /// that didn't.
    /// </summary>
    [JsonIgnore] internal int EnemyTurnNext = -1;
    /// <summary>
    /// Where the move of the enemy at <see cref="EnemyTurnNext"/> stopped for what one of its steps or hits set off (SimEngine.RunMove), to go on from
    /// once that has run; null when no move is stopped. In the key while set, with the enemy whose move it is (<see cref="PerformingMove"/>).
    /// </summary>
    [JsonIgnore] internal MovePlace? MoveStoppedAt;
    /// <summary>How many enemies act this enemies' turn (CombatManager.ExecuteEnemyTurn's Enemies.ToList()). The engine's scratch for the turn.</summary>
    [JsonIgnore] internal int EnemiesActing;
    /// <summary>The enemies the enemies' turn's start killed (their poison), which never act. The engine's scratch for the turn; never changed once made.</summary>
    [JsonIgnore] internal int[]? PoisonedAtTheirTurnStart;
    /// <summary>
    /// The enemy whose move is running (MonsterModel.IsPerformingMove), or null: killed during it (your Thorns hitting back), its powers still listen
    /// until the move ends (beta's CreatureCmd.Kill leaves them on it; MonsterModel.PerformMove takes them off after the move), unless main's rule
    /// takes them at its death (MainRule.PowersGoAtDeath). The engine's scratch: set and cleared around each move.
    /// </summary>
    public int? PerformingMove;
    /// <summary>
    /// The player whose attack is running (AttackCommand.Execute's attacker: Creature.IsAttacking), or Who.None: killed during it (an enemy's Thorns),
    /// they keep their powers and listen until the attack is over (beta's CreatureCmd.Kill; AttackCommand.Execute puts them out then:
    /// SimEngine.AttackOver), unless main's rule puts them out at their death (MainRule.PowersGoAtDeath). The engine's scratch: set and cleared
    /// around each attack of a play.
    /// </summary>
    public int AttackingPlayer = Who.None;
    /// <summary>
    /// The Osty whose attack is running (AttackCommand.FromOsty), alive as it started, or Who.None: once his HP is gone the attack hits no more
    /// (AttackCommand's loop: if (Attacker.IsDead) break). The engine's scratch: set and cleared around each attack of a play.
    /// </summary>
    public int AttackingOsty = Who.None;

    /// <summary>
    /// The history ledger's questions (decision #191): every query of the game's log of the fight that the cards, relics and powers on this
    /// board ask, each player's count of it seeded by the adapter (SimPlayer.Turn, SimPlayer.Fight) and counted forward by the simulator's
    /// own events (SimEngine.Record). Shared by every branch and never changed.
    /// </summary>
    public IReadOnlyList<HistoryQuery> History { get => _board.History; set => BoardToChange().History = value; }

    /// <summary>A card event is being dispatched (draw, exhaust, discard...): what fires then is an indirect proc (the Indirect procs setting).</summary>
    internal bool IndirectNow;
    /// <summary>The card event being told is an Ethereal card its owner's turn end exhausts (AfterCardExhausted's causedByEthereal: HookFact.CausedByEthereal).</summary>
    internal bool EtherealNow;
    /// <summary>
    /// The card a power application being worked out names as its cardSource (PowerCmd.Apply's: decision #494), as the identity of its card play
    /// (SimCardPlay.Serial), 0 for none: set by SimEngine.ApplyPower while Hook.BeforePowerAmountChanged and Hook.ModifyPowerAmountGiven's passes run
    /// (HookFact.PowerCardSource), 0 between steps.
    /// </summary>
    internal int PowerCardSource;

    /// <summary>The card play being resolved (its hooks and actions read it): the play in progress's (<see cref="PlayInProgress"/>).</summary>
    internal SimCardPlay? CurrentPlay
    {
        get => _play?.Play;
        set { if (value != null || _play != null) PlayToChange().Play = value; }
    }
    /// <summary>The attacks started in this simulation, and the attack in progress (Vigor, Aim...), a card's or an enemy's.</summary>
    internal int AttackSerial, CurrentAttack;
    /// <summary>The hit of the attack in progress being dealt (its index: every target takes it before the next), an enemy's or a card's (Suck's hits).</summary>
    internal int CurrentHit;
    /// <summary>
    /// The attack in progress's results so far (AttackCommand.Results: decision #421), the latest first: each damage result of its hits, whom it landed on
    /// and the HP it took past block. Null outside an attack and before its first result; shared by copies (never changed, only added to).
    /// </summary>
    internal AttackResult? AttackResults;
    /// <summary>The enemy turn is under way (the players' side's turn is over: Inferno doesn't react).</summary>
    internal bool EnemyTurnNow;
    /// <summary>
    /// The side whose turn is ending while a turn's end runs (CombatManager's side for Hook.BeforeSideTurnEnd and AfterSideTurnEnd: the players' as
    /// your turn ends, the enemies' after their turn), None otherwise: what a turn's-end hook's side and participants are (decision #303).
    /// </summary>
    internal TurnSide SideEnding;
    /// <summary>
    /// The side whose turn is starting while a turn's start runs (CombatManager.StartTurn's side for Hook.BeforeSideTurnStart, AfterSideTurnStart and
    /// the players' SetupPlayerTurn hooks): the players', as their next turn starts in a projection (decision #306), whose creatures (players and
    /// their pets) take part; None otherwise (the enemies' turn start is the enemy turn's: EnemyTurnNow).
    /// </summary>
    internal TurnSide SideStarting;
    /// <summary>
    /// The players taking the extra turn under way (CombatManager's PlayersTakingExtraTurn), until its end has run: the board's, read by the adapter
    /// (decision #927), or one a projection is in (decision #906). They alone start and end it, without their pets (StartTurn's creaturesStartingTurn). Null
    /// in every other turn, which every player of the side takes. Shared, never changed.
    /// </summary>
    public int[]? ExtraTurnPlayers;
    /// <summary>The player is among those the players' turn under way is for: everyone, but in an extra turn those taking it.</summary>
    internal bool TurnIsFor(int player) => ExtraTurnPlayers == null || Array.IndexOf(ExtraTurnPlayers, player) >= 0;
    /// <summary>
    /// The players' side's powers as their next turn started in a projection (decision #585: Creature.BeforeTurnStart sets each power's AmountOnTurnStart
    /// to its amount, on every creature of the side, before Hook.BeforeSideTurnStart), each player's and each living pet's set by its id: what a hook's
    /// AmountOnTurnStart reads (HookFact.AmountOnTurnStart), 0 for a power put on since. Set as that turn starts, cleared as its start ends (nothing
    /// after it reads one); null otherwise, where a read is unknown. The sets are shared, never changed.
    /// </summary>
    internal (int Owner, PowerSet Powers)[]? PowersAsTurnStarted;

    /// <summary>
    /// A creature's powers as its side's turn started (<see cref="PowersAsTurnStarted"/>): none for one of the players' side that wasn't there (a pet
    /// summoned since); null where it isn't known (no such turn start here, or an enemy's).
    /// </summary>
    internal PowerSet? PowersAsTurnStartedOf(int owner)
    {
        if (PowersAsTurnStarted == null || Who.IsEnemy(owner)) return null;
        foreach (var (who, powers) in PowersAsTurnStarted)
            if (who == owner) return powers;
        return PowerSet.Empty;
    }

    /// <summary>
    /// In a projection's later turns your hand is left out (decision #304: what you'd draw is a roll): a draw then gives nothing the simulation
    /// follows, as the turn's own hand draw (SimEngine.ProcCardEvent).
    /// </summary>
    internal bool HandLeftOut;
    /// <summary>
    /// A projection's run (decision #308): it follows only what the forecast shows (each creature's powers and what they keep, the enemies' moves and
    /// stuns), never anyone's HP or death: no damage or HP loss takes any, no kill or heal changes it (its hits still run their hooks), so every
    /// condition on HP reads as it stands now, and branches that differ only in what isn't followed (HP, block, hands, draws, energy, orbs) are one
    /// (SimState.Key).
    /// </summary>
    internal bool Forecasting;
    /// <summary>
    /// A projection where a listener on the board hearing what a command it goes past sets off makes the state unknown (decision #867: SimEngine.SkipHeard):
    /// the forecast audit's (its checks count it as a gap); the Intent Forecast's own leaves it out, so what it shows doesn't change.
    /// </summary>
    internal bool ListenersOfSkipsUnknown;
    /// <summary>
    /// A projection's first part, up to the enemy turn that follows ending yours now (decision #571) and your next turn's start (decision #937): the enemies' HP is followed there, as Run does,
    /// so a stun on an HP threshold the turn's end or their turn's start crosses (Shriek at the enemy's own poison tick) comes, and their next moves
    /// are rolled on the HP it leaves. A loss that would kill isn't followed (a projection works out no death: decision #308), nor is your HP or a
    /// teammate's. Its HP is part of a branch's key while followed.
    /// </summary>
    internal bool FollowsEnemyHp;

    /// <summary>
    /// Pets' HP and deaths are followed (decision #936): outside a projection, and in one as long as the enemies' HP is (FollowsEnemyHp). Osty takes a hit
    /// your block lets through as long as he's alive, so what reaches you past him (Suck's Strength, Paper Cuts) rests on when he dies.
    /// </summary>
    internal bool FollowsPets => !Forecasting || FollowsEnemyHp;

    /// <summary>
    /// A projection held to the auto-plays that happened as the turn ended (decision #588: SimEngine.Project's <see cref="AutoPlaysHeld"/>), up to
    /// that turn's auto-play phase: branches that auto-played other cards stay apart there (their picks are part of a branch's key), so the ones that
    /// made the plays that happened can be kept.
    /// </summary>
    internal bool KeepsAutoPlaysApart;

    /// <summary>
    /// The least id a creature joining takes (decision #601): a projection's phase run without a creature that's in the fight only by a chance
    /// (SimEnemy.PresentChance) keeps its id taken, so a creature joining there isn't given it, and the phase's branches never hold two creatures
    /// under one id. 0 elsewhere: the next id is one past the enemies'.
    /// </summary>
    internal int EnemyIdsFrom;

    /// <summary>The id the next creature to join takes: one past every enemy's, and no less than <see cref="EnemyIdsFrom"/>.</summary>
    internal int NextEnemyId()
    {
        var id = EnemyIdsFrom;
        foreach (var enemy in Enemies) id = Math.Max(id, enemy.Id + 1);
        return id;
    }

    /// <summary>
    /// The enemies whose death before your next turn is certain, as a projection found it (decision #909: SimEngine.CertainDeaths): their deaths are
    /// followed there, with what each sets off. Null: none, every loss that would kill kept as one not followed. Shared by the branches, never changed.
    /// </summary>
    internal IReadOnlySet<int>? DiesForCertain;

    /// <summary>
    /// A projection follows this enemy's death where it comes (decision #909): one certain to come (<see cref="DiesForCertain"/>), while the enemies' HP is
    /// followed, unless a loss it didn't follow may have killed it already, as then when it died isn't known.
    /// </summary>
    internal bool FollowsDeathOf(SimEnemy enemy) => FollowsEnemyHp && DiesForCertain is { } certain && certain.Contains(enemy.Id) && !enemy.MayHaveDiedUnfollowed;

    /// <summary>
    /// Whether <paramref name="enemy"/> loses <paramref name="loss"/> HP: anywhere but a projection, and in one where it's followed (a loss that kills only
    /// where its death is: FollowsDeathOf). One it doesn't lose is kept as a loss not followed (decision #848: SimEnemy.LosesUnfollowed, by the caller, on
    /// the enemy it holds).
    /// </summary>
    internal bool EnemyLoses(SimEnemy enemy, int loss) => !Forecasting || FollowsHpOf(enemy) && (enemy.Hp > loss || FollowsDeathOf(enemy));

    /// <summary>
    /// Whether this enemy's HP is followed: anywhere but a projection, and in one through its first enemy turn (<see cref="FollowsEnemyHp"/>) and your next
    /// turn's start (decision #937), but there one that's a roll (SimEnemy.HpRolled), whose loss is kept as one not followed.
    /// </summary>
    internal bool FollowsHpOf(SimEnemy enemy) => !Forecasting || FollowsEnemyHp && !(enemy.HpRolled && SideStarting == TurnSide.Players);

    /// <summary>
    /// An enemy's HP loss a projection doesn't follow (decision #848: a kill, int.MaxValue; an HP set lower; max HP lost), kept on it
    /// (SimEnemy.HpLossNotFollowed). Nothing outside a projection, or for a creature that isn't a living enemy.
    /// </summary>
    internal void LosesUnfollowed(int enemyId, int loss)
    {
        if (!Forecasting || loss <= 0 || Enemy(enemyId) is not { Alive: true }) return;
        MutableEnemy(enemyId)!.LosesUnfollowed(loss);
    }

    /// <summary>
    /// While a projection asks a test again at the other end of the HP range its losses not followed leave (decision #851: a kill's, ReadModel.HoldsAtEitherHp;
    /// decision #855: any other test of an enemy's HP, a read model's (ReadModel.AtEitherHp) and a condition's (SimEngine.Holds)), a test of an enemy's HP
    /// reads it less those losses (SimEnemy.HpAtTheLeast), the least it may hold by then, and one they may have killed isn't alive. Set and cleared around
    /// that one question (AskedLessUnfollowed); never kept.
    /// </summary>
    internal bool EnemyHpLessUnfollowed => _enemyHpLessUnfollowed;
    private bool _enemyHpLessUnfollowed;

    /// <summary>
    /// A question around the one being asked asks it at both ends of the HP range itself, and decides what a split answer means: a projection's kill
    /// (decision #851: ReadModel.HoldsAtEitherHp), where either end holding is a kill that may happen, or a read model's test or value of the range
    /// (decision #857: ReadModel.AtEitherHp), whose own ends decide it. The tests and values inside it don't take a split answer of their own as unknown
    /// (decisions #855, #857). Set around that one question (AskedInsideAnHpRangeQuestion); never kept.
    /// </summary>
    internal bool HpRangeAskedAround => _hpRangeAskedAround;
    private bool _hpRangeAskedAround;

    /// <summary>A question asked of the state inside one of its scopes (AskedLessUnfollowed, AskedInsideAnHpRangeQuestion), with what it asks.</summary>
    internal delegate TAnswer ScopedQuestion<TAsked, TAnswer>(SimState state, in TAsked asked);

    /// <summary>
    /// <paramref name="question"/> asked with EnemyHpLessUnfollowed set (decision #856): the flag is as it was once the question is answered, or throws,
    /// so no caller can leave it set. Nothing is allocated: a question kept in a static field, what it asks a struct.
    /// </summary>
    internal TAnswer AskedLessUnfollowed<TAsked, TAnswer>(ScopedQuestion<TAsked, TAnswer> question, in TAsked asked)
    {
        var before = _enemyHpLessUnfollowed;
        _enemyHpLessUnfollowed = true;
        try { return question(this, in asked); }
        finally { _enemyHpLessUnfollowed = before; }
    }

    /// <summary><paramref name="question"/> asked with HpRangeAskedAround set (decision #856), as AskedLessUnfollowed sets its own.</summary>
    internal TAnswer AskedInsideAnHpRangeQuestion<TAsked, TAnswer>(ScopedQuestion<TAsked, TAnswer> question, in TAsked asked)
    {
        var before = _hpRangeAskedAround;
        _hpRangeAskedAround = true;
        try { return question(this, in asked); }
        finally { _hpRangeAskedAround = before; }
    }

    /// <summary>
    /// An enemy's HP as a test asks it (decision #855): the least it may hold while EnemyHpLessUnfollowed, else the HP the state holds; one that's a roll
    /// (SimEnemy.HpRolled) holds the least of its values, and is as much as any there (decision #933).
    /// </summary>
    internal int HpAsAsked(SimEnemy enemy) => EnemyHpLessUnfollowed ? enemy.HpAtTheLeast : enemy.HpRolled ? MoreThanAnyHp : enemy.Hp;

    /// <summary>More HP than any creature has: a rolled HP's most, where a test asks both its ends (its values aren't kept).</summary>
    private const int MoreThanAnyHp = 999_999_999;

    /// <summary>
    /// A living enemy's HP is a range, not the number the state holds: a loss a projection didn't follow (AnyEnemyLossNotFollowed), or an HP that's a roll,
    /// in a projection or not (decision #933).
    /// </summary>
    internal bool AnyEnemyHpARange()
    {
        foreach (var enemy in Enemies) if (enemy.Alive && (enemy.HpRolled || Forecasting && enemy.HpLossNotFollowed > 0)) return true;
        return false;
    }

    /// <summary>
    /// An enemy alive as a test asks it (decisions #855, #857): one a loss not followed may have killed isn't while EnemyHpLessUnfollowed, in a move's
    /// condition and a read model's test, count or list of the living alike.
    /// </summary>
    internal bool AliveAsAsked(SimEnemy enemy) => enemy.Alive && !(EnemyHpLessUnfollowed && enemy.MayHaveDiedUnfollowed);

    /// <summary>A living enemy has an HP loss the projection didn't follow (SimEnemy.HpLossNotFollowed): its HP is a range, not the one the state holds.</summary>
    internal bool AnyEnemyLossNotFollowed()
    {
        foreach (var enemy in Enemies) if (enemy.Alive && enemy.HpLossNotFollowed > 0) return true;
        return false;
    }

    /// <summary>
    /// The side the game's CombatState.CurrentSide is on is the enemies': the side ending while a turn's end runs (SideEnding), the side starting
    /// while a turn's start runs (SideStarting), else the enemy turn under way (EnemyTurnNow).
    /// </summary>
    internal bool EnemiesSideNow => SideEnding != TurnSide.None ? SideEnding == TurnSide.Enemies : SideStarting != TurnSide.None ? SideStarting == TurnSide.Enemies : EnemyTurnNow;
    /// <summary>Your side's turn is ending (EndOfTurn): block and damage from models go into the Incoming Damage breakdown.</summary>
    internal bool EndOfTurnNow;
    /// <summary>Relics' and powers' names as the game shows them ("id:Name"), and a card's that plays as your turn ends ("card:Name": I Am Invincible's), for the Incoming Damage breakdown. Shared, never changed.</summary>
    public Dictionary<string, string> Titles { get => _board.Titles; set => BoardToChange().Titles = value; }
    /// <summary>
    /// What models bound to a card play at BeforeCardPlayed (the game's amountsForPlayedCards: Afterimage, Gravity, Strangle...),
    /// "Name@owner" → amount; taken at AfterCardPlayed. A power the play itself applies isn't bound, so it doesn't fire on it.
    /// </summary>
    internal NamedCounts Bound = NamedCounts.Empty;
    /// <summary>The first hit of a card's attack on each enemy (enemy id → damage), for the damage-formula audit.</summary>
    internal ImmutableSortedDictionary<int, int> FirstHits = ImmutableSortedDictionary<int, int>.Empty;
    /// <summary>
    /// What was raised inside a hit or a death, in the order raised (decision #835), told once it's over (DrainPending): card events (SimEngine.Raise),
    /// cards made into a player's draw pile (Personal Hive's Dazed), the creatures enemies' deaths add (SimEnemy.Spawns, each by its class and place:
    /// SpawnStep) and powers landed (SimEngine.ApplyInHit), their listeners told.
    /// </summary>
    internal ImmutableArray<PendingRaised> Pending = ImmutableArray<PendingRaised>.Empty;
    /// <summary>Something raised inside a hit or a death waits to run (DrainPending).</summary>
    internal bool HasPending => !Pending.IsEmpty;
    /// <summary>The damage the current attack's hits dealt, blocked, unblocked and overkill (Blossom Shot's Stretch); reset as each attack starts.</summary>
    internal int AttackDealt;
    /// <summary>The card play in progress': how many times it plays (SimEngine.DecideCardPlay); 0 outside one.</summary>
    internal int PlayCountNow
    {
        get => _play?.PlayCount ?? 0;
        set { if (value != 0 || _play != null) PlayToChange().PlayCount = value; }
    }

    /// <summary>The card plays started in this simulation: the next one's SimCardPlay.Serial is one more (decision #267).</summary>
    internal int CardPlaysStarted;
    /// <summary>The card play in progress': where the card goes after (SimEngine.DecideCardPlay); Default outside one.</summary>
    internal SimResultLocation PlayResultLocation
    {
        get => _play?.Location ?? SimResultLocation.Default;
        set { if (value != SimResultLocation.Default || _play != null) PlayToChange().Location = value; }
    }
    /// <summary>
    /// The card the play in progress took from the hand an end-of-turn pick takes from (SimPlayer.AutoHand: decision #606), as it was there: a card a
    /// power sends back to that hand (Feral) joins it again as that card. Null where it wasn't there (another play's, or none). Not in the branch key:
    /// every branch of one play took the same card.
    /// </summary>
    internal SimHandCard? PlayedFromAutoHand
    {
        get => _play?.FromAutoHand;
        set { if (value != null || _play != null) PlayToChange().FromAutoHand = value; }
    }
    /// <summary>
    /// What the card play in progress changed of its card (decision #218): the upgrades so far (SimEngine.UpgradeCardInPlay), its upgraded copy (the
    /// card play's, CardPlayAction.Upgraded) and the keywords added (SimEngine.KeywordCardInPlay); none outside one.
    /// </summary>
    internal CardChanges PlayChanges
    {
        get => _play?.Changes ?? CardChanges.None;
        set { if (!value.IsNone || _play != null) PlayToChange().Changes = value; }
    }
    internal int PlayUpgrades => PlayChanges.Upgrades;

    /// <summary>A card play's changes to its card (SimState.PlayChanges).</summary>
    internal readonly record struct CardChanges(int Upgrades, CardVersion? Upgraded, NamedCounts Keywords)
    {
        public static readonly CardChanges None = new(Upgrades: 0, Upgraded: null, NamedCounts.Empty);
        /// <summary>No change: <see cref="None"/>'s values, its keywords the empty set itself.</summary>
        public bool IsNone => Upgrades == 0 && Upgraded == null && ReferenceEquals(Keywords, NamedCounts.Empty);
    }
    /// <summary>The enemy a shot's arrow is flying at (spent before the attack, impaling after it); -1 none.</summary>
    internal int ArrowAwayAt = Who.None;
    /// <summary>The card a card event is about, when known (the played card exhausting itself: Burning Sticks).</summary>
    internal SimCard? EventCard;
    /// <summary>
    /// The pool a made card the event is about was drawn from, where its class isn't read but its pool is (decision #682: CardEventAction.Pool), for the
    /// ledger's questions of it; null otherwise. Set and given back with <see cref="EventCard"/>.
    /// </summary>
    internal SimCardPool? EventPool;
    /// <summary>
    /// The card whose draw the AfterCardDrawn listeners are answering (from the draw pile: SimEngine.Drawn), null otherwise: Iteration
    /// reads that it's a Status, Pagestorm that it's Ethereal, Void's own hook that it's itself. A draw inside a listener's sets its own
    /// card and gives the outer one back.
    /// </summary>
    internal SimDrawCard? DrawnCard;
    /// <summary>
    /// Its id in its owner's hand (-1000 - Drawn as it joined: SimEngine.Drawn), for a listener that changes it there after other listeners' draws (decision
    /// #719: Confused's cost roll, after Iteration's draw in listener order).
    /// </summary>
    internal int DrawnCardId;
    /// <summary>
    /// The card being drawn left its owner's hand in Hook.AfterCardDrawn's early pass (an AfterCardDrawnEarly auto-played it: Hellraiser's Strike, decision
    /// #718): a cost set at random after the early pass isn't set on a card in the hand (SimEngine.Drawn, SimEngine.RollDrawnCost). The draw's own: a draw inside it
    /// gives it back as it ends (SimEngine.FireCardEvent).
    /// </summary>
    internal bool DrawnCardLeftHand;
    /// <summary>
    /// While a take's cards are exhausted in an order the simulator doesn't hold, with energy to give for one that acts when exhausted after them all
    /// (decision #732: SimEngine.WatchingEnergyLoss): 1 watching, 2 an energy loss (PlayerCmd.LoseEnergy) stopped at 0 meanwhile, so where that energy came
    /// among them would change what's left. 0 otherwise.
    /// </summary>
    internal int EnergyLossWatch;
    /// <summary>
    /// The enemies the orb being evoked acted on (OrbModel.Evoke's targets: its hit's, each roll's own), until AfterOrbEvoked is told them
    /// (SimEngine.Evoke): branches that hit different ones stay apart until then. Null: no evoke in progress.
    /// </summary>
    internal int[]? OrbTargets;
    /// <summary>Card events during the current card play, for its player (Unceasing Top: nothing drawn or created).</summary>
    internal CardEventCounts PlayEvents = CardEventCounts.None;
    /// <summary>
    /// What the current card play logged of the questions that leave a play's own entries out or count a play once (HistoryQuery.ExceptThisPlay,
    /// PerCardPlay: Unmovable's block gains), by the question's key, in its player's ledger; empty at each play's start, and outside a play (read only
    /// while one is in progress: SimEngine.Record, HistoryCount).
    /// </summary>
    internal NamedCounts PlayLogged
    {
        get => _play?.Logged ?? NamedCounts.Empty;
        set { if (!ReferenceEquals(value, NamedCounts.Empty) || _play != null) PlayToChange().Logged = value; }
    }
    /// <summary>The cards the current play's last take took (TakeFromHandAction; SimCount.CardsTaken), 0 at each play's start.</summary>
    internal int PlayTaken
    {
        get => _play?.Taken ?? 0;
        set { if (value != 0 || _play != null) PlayToChange().Taken = value; }
    }
    /// <summary>
    /// Through the current card play, each filtered take's cards in its owner's hand (TakeFromHandAction.Filter): set as the card play
    /// starts, then followed as cards leave and join the hand. Data 1: not known any more (a card joined whose kind wasn't read).
    /// </summary>
    internal NamedCounts TakeMatching
    {
        get => _play?.Matching ?? NamedCounts.Empty;
        set { if (!ReferenceEquals(value, NamedCounts.Empty) || _play != null) PlayToChange().Matching = value; }
    }
    /// <summary>The current play's last attack killed a creature it hit (SimTest.AttackKilled), false at each play's start and each attack's.</summary>
    internal bool AttackKilled
    {
        get => _play?.Killed ?? false;
        set { if (value || _play != null) PlayToChange().Killed = value; }
    }
    /// <summary>
    /// The answers of the card code's tests the current play asked (SimCondition.At: 1 held, 2 didn't, 3 not known), kept for the rest of the
    /// play as the code asks each once (decision #190); empty at each play's start.
    /// </summary>
    internal NamedCounts PlayTests
    {
        get => _play?.Tests ?? NamedCounts.Empty;
        set { if (!ReferenceEquals(value, NamedCounts.Empty) || _play != null) PlayToChange().Tests = value; }
    }
    /// <summary>
    /// The card the current play's pick from its player's hand took (decision #437: its id in SimPlayer.AutoHand or UnplayableHand; 0, a card there the
    /// simulation doesn't follow), so every change its code makes to the picked card lands on the one card (Transfigure's cost and replay); null before
    /// the play picks, and at each play's start (a replay picks again). Part of the key while set.
    /// </summary>
    internal int? PlayPicked
    {
        get => _play?.Picked;
        set { if (value != null || _play != null) PlayToChange().Picked = value; }
    }
    /// <summary>
    /// A cost change the current play made on its pick from a pile (ChangeCostsAction.FromPile: Liquid Memories' card free this turn), waiting for the take
    /// that puts that card into the hand (SimEngine.TakeToHand: it changes the card as it joins); null otherwise, and at each play's start and end.
    /// </summary>
    internal ChangeCostsAction? PlayPickedCost
    {
        get => _play?.PickedCost;
        set { if (value != null || _play != null) PlayToChange().PickedCost = value; }
    }

    /// <summary>
    /// The card play in progress's own context (decision #527): the fields above that read <c>_play</c>, every one at its default outside a card play, so
    /// outside one (your turn's end, the enemy turn, where most copies are made) there's none, and a copy shares it until it changes one (copy on write,
    /// as teammates are shared: <see cref="PlayToChange"/>). A field set to its default with none in progress makes none; a card play's end lets it go
    /// (<see cref="EndCardPlay"/>). Only SimState reads or writes it, through those properties, so no write can reach a copy that shares it.
    /// </summary>
    private sealed class PlayInProgress
    {
        public SimCardPlay? Play;
        public NamedCounts Logged = NamedCounts.Empty, Matching = NamedCounts.Empty, Tests = NamedCounts.Empty;
        public int Taken, PlayCount, HandChangesBy;
        public bool Killed;
        public SimResultLocation Location;
        public CardChanges Changes = CardChanges.None;
        public int? Picked;
        public ChangeCostsAction? PickedCost;
        public IReadOnlyList<SimDrawGroup>? HandChanges;
        public SimHandCard? FromAutoHand;

        public PlayInProgress Copy() => (PlayInProgress)MemberwiseClone();
    }

    private PlayInProgress? _play;

    /// <summary>
    /// The board's own facts (decision #767): what the adapter reads once and a run (almost) never changes (the fight's log questions, the models' values
    /// and titles, the main-branch rules, the turn and round, the encounter's slots, the teammates before you, the picks you made), held in one object
    /// every copy shares until one changes a fact (copy on write, as the play in progress is: <see cref="BoardToChange"/>), so a copy carries one
    /// reference for them. A collection in it is shared as it was when each was a field of its own (never changed in place during a run). Only SimState
    /// reads or writes it, through the properties named like its fields.
    /// </summary>
    private sealed class BoardFacts
    {
        public IReadOnlyList<HistoryQuery> History = Array.Empty<HistoryQuery>();
        public Dictionary<string, int> Vars = new();
        public Dictionary<string, decimal> Fractions = new();
        public Dictionary<string, string> Titles = new();
        public IReadOnlyList<IReadOnlyList<SimPickedCard>>? MadePicks;
        public int? EncounterSlots;
        public MainRule MainRules;
        public int TurnNumber, RoundNumber, TeammatesBeforeMe;
        public int[]? TeammateTurnNumbers;

        public BoardFacts Copy() => (BoardFacts)MemberwiseClone();
    }

    private BoardFacts _board = new();
    /// <summary>The board's facts are shared with another copy: the next change copies them first.</summary>
    private bool _boardShared;

    /// <summary>The board's facts, to change: copied for this state first where they're shared.</summary>
    private BoardFacts BoardToChange()
    {
        if (_boardShared) _board = _board.Copy();
        _boardShared = false;
        return _board;
    }
    /// <summary>The play in progress is shared with another copy (or a frame put aside): the next change copies it first.</summary>
    private bool _playShared;

    /// <summary>The play in progress, to change: made where there's none, copied for this state first where it's shared.</summary>
    private PlayInProgress PlayToChange()
    {
        if (_play == null) _play = new PlayInProgress();
        else if (_playShared) _play = _play.Copy();
        _playShared = false;
        return _play;
    }

    /// <summary>
    /// A card play is over (SimEngine.RunCardPlay, after its card has gone where it goes): its context goes, but where its card goes for a play from a
    /// pile (<paramref name="fromPile"/>: SimEngine.PlayFromPile reads it, then puts the outer play's frame back) and the hand's changes a play around it
    /// keeps (decision #440: an auto-play's own end leaves them to the play that keeps them).
    /// </summary>
    internal void EndCardPlay(bool fromPile)
    {
        var play = _play;
        if (play == null) return;
        var location = fromPile ? play.Location : SimResultLocation.Default;
        var keptByAnother = play.HandChanges != null && play.Play?.Serial != play.HandChangesBy;
        _play = null;
        _playShared = false;
        PlayResultLocation = location;
        if (keptByAnother) (PlayHandChanges, PlayHandChangesBy) = (play.HandChanges, play.HandChangesBy);
    }

    /// <summary>
    /// What a card play inside another (an auto-play) puts aside and gives back: the outer play's own context, and its attack and events. The hand's changes
    /// and a pick's waiting cost aren't given back: the play inside adds to the hand's changes (decision #440), and its own start and end clear the cost.
    /// The context is held as an object: its class is SimState's own, so nothing else can change it.
    /// </summary>
    internal readonly record struct PlayFrame(object? Play, CardEventCounts Events, int Attack, AttackResult? Results);

    internal PlayFrame SaveFrame()
    {
        if (_play != null) _playShared = true; // the frame holds it as it is now
        return new(_play, PlayEvents, CurrentAttack, AttackResults);
    }

    internal void RestoreFrame(PlayFrame frame)
    {
        var (handChanges, handChangesBy, pickedCost) = (PlayHandChanges, PlayHandChangesBy, PlayPickedCost);
        _play = (PlayInProgress?)frame.Play;
        _playShared = _play != null; // the frame's, which every branch of the play inside is given back
        (PlayEvents, CurrentAttack, AttackResults) = (frame.Events, frame.Attack, frame.Results);
        (PlayHandChanges, PlayHandChangesBy, PlayPickedCost) = (handChanges, handChangesBy, pickedCost);
    }

    /// <summary>
    /// The listeners (SimEngine.Listeners), kept until what they were built from changes: one object, so the reference is written whole. A start is
    /// shared by the searches of its card's targets (SimJob), and one asking its listeners first keeps them on it as another copies it: a copy has the
    /// list with what it was built from, or neither (decision #885).
    /// </summary>
    internal ListenersKept? ListenerCache;
    /// <summary>
    /// The thread's last stamp (ListenerStamps.Now) when ListenerCache was last found current: while no new stamp has been given on the thread, nothing
    /// it was built from has changed.
    /// </summary>
    internal long ListenersCheckedAt;

    /// <summary>The run's work counter (SimEngine.Run sets it; every copy of the state shares it).</summary>
    internal SimWork? Work;

    /// <summary>A player by id (Who.You, Who.Teammate(k)); null for any other creature, or a teammate not in this fight.</summary>
    public SimPlayer? Player(int id) => id == Who.You ? You : Who.TeammateIndex(id) is var teammateIndex and >= 0 && teammateIndex < Teammates.Count ? Teammates[teammateIndex] : null;

    /// <summary>A player by id, to change (a teammate shared between branches is copied for this branch first).</summary>
    public SimPlayer MutablePlayer(int id) => id == Who.You ? You : MutableTeammate(Who.TeammateIndex(id));

    /// <summary>
    /// The player takes part in what their side does: a teammate while alive; you unless you're dead while a teammate lives (decision #456: a dead
    /// player is out of the fight). With every player dead the fight is lost, and you're followed as before (what would land on you through what you had).
    /// </summary>
    public bool TakesPart(int id) => id == Who.You ? !You.Died || !AnyTeammateAlive() : Player(id) is { Hp: > 0 };

    private bool AnyTeammateAlive()
    {
        foreach (var teammate in Teammates) if (!teammate.Died) return true;
        return false;
    }

    /// <summary>
    /// The creature is among the participants of the side's turn now ending (a SideTurnEnd hook's participants.Contains): a player taking part as
    /// your turn ends, a living enemy as the enemies' turn does (CombatManager.EndEnemyTurnInternal: CreaturesOnCurrentSide).
    /// </summary>
    public bool EndsTheirTurn(int id) => EnemiesSideNow ? Enemy(id) is { Alive: true } : TakesPart(id) && TurnIsFor(id);

    /// <summary>
    /// The creature is among the participants of the side's turn now starting or ending (a side turn hook's participants.Contains): as the players'
    /// turn starts, a living player or a living pet of one (CombatManager.StartTurn: CreaturesOnCurrentSide); else as EndsTheirTurn.
    /// </summary>
    public bool TakesPartInTheTurn(int id)
    {
        if (SideStarting != TurnSide.Players || !Who.IsPet(id)) return EndsTheirTurn(id);
        if (ExtraTurnPlayers != null) return false;
        return Player(Who.PetOwnerOf(id)) is { } owner && owner.PetHp(Who.PetKindOf(id)) > 0;
    }

    /// <summary>Every player's id in player order (Who.InPlayerOrder).</summary>
    [JsonIgnore] public int[] PlayerIds => Who.InPlayerOrder(Teammates.Count, TeammatesBeforeMe);

    /// <summary>Teammate k, to change: copied for this branch first if it's shared.</summary>
    public SimPlayer MutableTeammate(int teammateIndex)
    {
        if (_teammatesShared)
        {
            // A loop rather than Select: no iterator for a copy made as often as a teammate's every change after a branch (decision #561).
            var own = new List<SimPlayer>(Teammates.Count);
            for (var i = 0; i < Teammates.Count; i++) own.Add(Teammates[i].Clone());
            Teammates = own;
            _teammatesShared = false;
        }
        return Teammates[teammateIndex];
    }

    /// <summary>
    /// A run's first copy of its start (SimEngine.Run, Project, a script's scratch run), with <paramref name="work"/>: its teammates its own copies, so the
    /// keys its branches keep on the teammates they share (SimPlayer.KeyOf, decision #498) are never kept on the start's, which its caller may change
    /// before the next run.
    /// </summary>
    internal static SimState StartOfRun(SimState start, SimWork work)
    {
        var first = start.Clone(shareEnemies: false);
        first.Work = work;
        first.PowersLanded = Array.Empty<string>(); // this run's own (a start taken from an earlier run's branch has that run's)
        if (first.Teammates.Count > 0) first.MutableTeammate(0);
        return first;
    }

    /// <summary>
    /// A copy of this start with the picks the game shows you made inside the play (decision #438: the play audit's), so its run follows only the options
    /// they match; this one where there are none.
    /// </summary>
    public SimState WithMadePicks(IReadOnlyList<IReadOnlyList<SimPickedCard>> made)
    {
        if (made.Count == 0) return this;
        var picked = Clone(shareEnemies: false);
        picked.MadePicks = made;
        picked.MadePickAt = 0;
        picked.MadePickUsed = 0;
        return picked;
    }

    /// <summary>
    /// A copy of this start with the cards the game shows auto-played inside the play (decision #738: the play audit's), so its run follows only the
    /// branches that played them; this one where there are none.
    /// </summary>
    public SimState WithMadeAutoPlays(IReadOnlyList<SimMadeAutoPlay> made)
    {
        if (made.Count == 0) return this;
        var held = Clone(shareEnemies: false);
        held.MadeAutoPlays = made;
        held.MadeAutoPlayAt = 0;
        return held;
    }

    /// <summary>
    /// A copy without the cards in teammates' hands (decision #25: what's shown uses only what you can see).
    /// Their hand size stays (it's on screen: Cloak Clasp, Screaming Flagon, Regret's amount); the cards
    /// that act from their hand at end of turn (Burn, Decay, Regret) and their Ethereal cards (which exhaust: Feel No
    /// Pain, Charon's Ashes, Forgotten Soul) are left out.
    /// </summary>
    public SimState WithoutTeammateHands()
    {
        var shown = Clone(shareEnemies: false);
        for (var teammateIndex = 0; teammateIndex < shown.Teammates.Count; teammateIndex++)
        {
            var player = shown.MutableTeammate(teammateIndex);
            player.TurnEndCards = new();
            player.ExhaustingInHand = new();
            player.Fading = player.UpgradableAtTurnEnd = player.GiveBackRead = 0;
            player.KeywordFading = Array.Empty<SimCard>();
            player.FadingTypes = null;
            player.Draw = null;
            player.MadeCards = null;
            player.Copies = null;
            player.Cards = CardSet.Empty;
            // Their Stampede and Simpleton stay (their powers are on screen); the hand they pick from doesn't: a pick due is any card it could hold as you
            // know their cards (decision #892: SimPlayer.Unseen, which stays), else unknown (decision #729: SimEngine.AutoPlayFromHand), never no play.
            player.AutoHand = player.UnplayableHand = null;
            player.ReplaysAhead = null;
            player.HandListsStale = false;
            player.PileAutoPlays = null;
            player.TakenFromDraw = null;
            player.ExhaustCards = null;
            // Which of their cards keep Retain is their hand's (decision #707): any may, so their hand after the flush is a range.
            player.MayRetain = player.HandCount;
            player.RetainIfUpgraded = 0;
        }
        return shown;
    }

    /// <summary>An identical branch merged into this one: per-play results keep the guarantee (smallest) and the possibility (largest).</summary>
    public void MergeResults(SimState state)
    {
        PlayHpReached = Math.Min(PlayHpReached, state.PlayHpReached);
        PlayHpLosses = Math.Min(PlayHpLosses, state.PlayHpLosses);
        PlayHpLost = Math.Min(PlayHpLost, state.PlayHpLost);
        Fired = MergeLog(Fired, state.Fired, every: true);
        FiredAny = MergeLog(FiredAny, state.FiredAny, every: false);
        Flashed = MergeLog(Flashed, state.Flashed, every: true);
        FlashedAny = MergeLog(FlashedAny, state.FlashedAny, every: false);
        foreach (var landed in state.PowersLanded) LogPowerLanded(landed);
        BoardCountUsed ??= state.BoardCountUsed; // diagnostics only (decision #675): either branch's
        // A projection's losses it didn't follow (decision #848): the most either lost, as what may have died is any branch's.
        if (Forecasting)
            foreach (var other in state.Enemies)
                if (other.HpLossNotFollowed > 0 && Enemy(other.Id) is { } enemy && enemy.HpLossNotFollowed < other.HpLossNotFollowed)
                    MutableEnemy(other.Id)!.HpLossNotFollowed = other.HpLossNotFollowed;
    }

    /// <summary>A power that landed (PowersLanded): its name added once, a new list only where it's new.</summary>
    internal void LogPowerLanded(string power)
    {
        foreach (var name in PowersLanded) if (name == power) return;
        var landed = new string[PowersLanded.Count + 1];
        for (var i = 0; i < PowersLanded.Count; i++) landed[i] = PowersLanded[i];
        landed[^1] = power;
        PowersLanded = landed;
    }

    /// <summary>Two play logs as one: every (the smaller of each, gone when either lacks it) or any (the larger).</summary>
    internal static PlayLog MergeLog(PlayLog log, PlayLog otherLog, bool every) => log.Merged(otherLog, every);

    /// <summary>Logs that <paramref name="source"/> fired, with the damage or block it caused.</summary>
    /// <param name="owner">Whose source it is: an enemy's is also logged as "Name@id", so two enemies' powers stay apart.</param>
    public void LogFired(string source, int amount = 0, int? owner = null) => LogAs(source, amount, owner, times: 1);

    /// <summary>
    /// More of what a firing gave, logged after it (each card a draw tab's source actually drew: decision #132), without counting
    /// another firing.
    /// </summary>
    public void LogAmount(string source, int amount, int? owner) => LogAs(source, amount, owner, times: 0);

    /// <summary>
    /// A read model's own Flash() ran (decision #199): logged in the flash log under the play log's names (yours and an enemy's under the plain
    /// name, an enemy's and a teammate's also as "Name@id").
    /// </summary>
    /// <param name="unknown">A flash on a condition the reader doesn't read: logged under its entry's unknown key (SimKeys.UnknownFlash).</param>
    public void LogFlash(string source, int owner, bool unknown = false)
    {
        void Under(string key)
        {
            if (unknown) key = SimKeys.UnknownFlash(key);
            // The two logs are one log until a merge tells them apart (decision #548): appended to once for both then.
            var flashed = Flashed.Plus(key, times: 1, data: 0);
            FlashedAny = ReferenceEquals(FlashedAny, Flashed) ? flashed : FlashedAny.Plus(key, times: 1, data: 0);
            Flashed = flashed;
        }
        var kind = Who.KindOf(owner);
        if (kind != CreatureKind.Teammate) Under(source);
        if (kind is CreatureKind.Teammate or CreatureKind.Enemy) Under(SimKeys.Owned(source, owner));
    }

    private void LogAs(string source, int amount, int? owner, int times)
    {
        // A teammate's firing is logged under them only (Name@id): its tab is theirs (decision #75), and the plain name stays
        // yours (and enemies'). An enemy's is logged under both. A firing set off by a card event is also under "~" (SimKeys).
        var kind = owner is { } id ? Who.KindOf(id) : CreatureKind.You;
        if (kind != CreatureKind.Teammate) LogUnder(source, amount, times);
        if (kind is CreatureKind.Teammate or CreatureKind.Enemy) LogUnder(SimKeys.Owned(source, owner!.Value), amount, times);
    }

    private void LogUnder(string key, int amount, int times)
    {
        Log1(key, amount, times);
        if (IndirectNow) Log1(SimKeys.Indirect(key), amount, times);
    }

    /// <summary>
    /// An indirect firing (from a card event) is also logged as "~Name" (and "~Name@id" for an enemy's or a teammate's). A
    /// teammate's firings are only under Name@id (CardTabs.FromLog reads them there).
    /// </summary>
    private void Log1(string key, int amount, int times = 1)
    {
        // Fired and FiredAny are one log until a merge tells them apart (every and any: MergeResults), so most branches append to one log for both
        // (decision #548), in place (decision #551).
        var fired = Fired.Plus(key, times, data: amount);
        FiredAny = ReferenceEquals(FiredAny, Fired) ? fired : FiredAny.Plus(key, times, data: amount);
        Fired = fired;
    }

    public SimState Clone() => Clone(SharesEnemies);

    /// <param name="shareEnemies">The copy holds this state's enemies (decision #545), each copied as a state changes it; false: copies of its own.</param>
    private SimState Clone(bool shareEnemies)
    {
#if DEBUG
        if (_spent) throw new InvalidOperationException(SpentRead);
#endif
        if (Work != null && ++Work.Copies > Work.CopyCap) throw new SimEngine.SimCapped(); // the work cap (SimWork.MaxCopies)
        return Copy(shareEnemies);
    }

    /// <summary>
    /// Copies of this state share its enemies (decision #545): inside a run (Work set), whose states are its own and stepped on its thread alone
    /// (decision #107). Outside one (a test's or the adapter's state, a run's start: StartOfRun) every copy has enemies of its own, so nothing a run
    /// changes reaches a state its caller holds, and a state a caller changes was never shared.
    /// </summary>
    private bool SharesEnemies => Work != null;


    /// <summary>
    /// The branch of one option of a roll or a pick from this state: a copy for every option but the last, and this state itself for the last (decisions
    /// #498, #502, #504: a copy fewer). That's right only while nothing reads this state as it was before the roll once its last option has it: each
    /// copy is made, and each share worked out, from what was read before. Under the test switch (GuardBranches, the Debug build's) the last option is a copy
    /// too, not counted, and this state is spent: every field cleared, and a later copy, key or player of it fails, so a read of it as the state before
    /// the roll fails or changes a test's result.
    /// </summary>
    internal SimState Branch(bool last)
    {
#if DEBUG
        if (_spent) throw new InvalidOperationException(SpentRead);
        if (last && GuardBranches)
        {
            var branch = Copy(SharesEnemies);
            Spend(branch);
            return branch;
        }
#endif
        return last ? this : Clone();
    }

    /// <summary>
    /// This state as far as a search that stopped part-way through it got (BranchSet.Each at the work cap): the last option of the rolls it was in, which
    /// had it (this state itself; under the test switch, the copy that took its place).
    /// </summary>
    internal SimState AsFarAsItGot()
    {
#if DEBUG
        var state = this;
        while (state._spentInto is { } into) state = into;
        return state;
#else
        return this;
#endif
    }

#if DEBUG
    /// <summary>
    /// The test switch for the reuse of a roll's state (SPIREQOL_GUARD_BRANCHES=1 for a whole run, read once; Guarding for one test's runs): Branch's last
    /// option a copy, the state it rolled from spent,
    /// and each teammate's kept key worked out again and held to the one kept (SimPlayer.KeyOf). Off by default; the Debug build only, so the Release
    /// build has none of it.
    /// </summary>
    internal static bool GuardBranches => GuardAll || (_guarding > 0 && GuardHere.Value);

    private static readonly bool GuardAll = Environment.GetEnvironmentVariable("SPIREQOL_GUARD_BRANCHES") == "1";

    /// <summary>The switch for one test's runs alone (Guarding), which the others running beside it don't see.</summary>
    private static readonly AsyncLocal<bool> GuardHere = new();

    /// <summary>How many tests have the switch on for their own runs: none, and nothing asks the AsyncLocal.</summary>
    private static int _guarding;

    /// <summary>The test switch on for what runs inside the using (a test's own runs), off again after.</summary>
    internal static IDisposable Guarding()
    {
        Interlocked.Increment(ref _guarding);
        GuardHere.Value = true;
        return new GuardOff();
    }

    private sealed class GuardOff : IDisposable
    {
        public void Dispose()
        {
            GuardHere.Value = false;
            Interlocked.Decrement(ref _guarding);
        }
    }

    /// <summary>The state a roll rolled from, once its last option has had it (the test switch's).</summary>
    private bool _spent;

    /// <summary>The copy its last option took in its place (the test switch's): where a search stopped part-way finds it (AsFarAsItGot).</summary>
    private SimState? _spentInto;

    private const string SpentRead = "a roll's state was read or copied as it was before the roll after its last option had it (SimState.Branch)";

    /// <summary>Every field cleared (references null, numbers 0, the weight NaN), so a read of it as the state before the roll fails or shows.</summary>
    private void Spend(SimState into)
    {
        foreach (var field in typeof(SimState).GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic))
            if (!field.IsInitOnly) field.SetValue(this, field.FieldType.IsValueType ? Activator.CreateInstance(field.FieldType) : null);
        Weight = double.NaN;
        _spent = true;
        _spentInto = into;
    }
#endif

    /// <summary>A copy of this state (Clone without the work cap's count).</summary>
    private SimState Copy(bool shareEnemies)
    {
        if (_play != null) _playShared = true; // the copy shares the play in progress until either changes it
        _boardShared = true; // and the board's facts
        var state = (SimState)MemberwiseClone();
        state.You = You.Clone();
        _teammatesShared = true;
        state._teammatesShared = true;
        state._boardShared = true;
        if (shareEnemies)
        {
            // Inside a run (decision #545): the copy holds the same enemies, each copied for a state only as that state changes it (MutableEnemy).
            state.Enemies = new List<SimEnemy>(Enemies);
            foreach (var enemy in Enemies) enemy.Share();
        }
        else
        {
            state.Enemies = new List<SimEnemy>(Enemies.Count);
            foreach (var enemy in Enemies) state.Enemies.Add(enemy.Clone());
        }
        if (Log)
        {
            state.EndOfTurnBlock = new(EndOfTurnBlock);
            state.Blockable = new(Blockable);
            state.Unblockable = new(Unblockable);
            state.EndOfTurnDamage = new(EndOfTurnDamage);
        }
        return state;
    }

    /// <summary>
    /// Identifies branches that can't diverge any more (same numbers everywhere that matters), so
    /// they're merged after each random event. Results that only differ in their logs merge too;
    /// the first one's logs are kept.
    /// </summary>
    public long Key() => Key(withChoices: true);

    /// <summary>A hash spread over 64 bits (SplitMix64's finalizer), so sums of them tell multisets apart.</summary>
    private static ulong Spread(int hash)
    {
        unchecked
        {
            var number = (ulong)(uint)hash + 0x9E3779B97F4A7C15UL;
            number = (number ^ (number >> 30)) * 0xBF58476D1CE4E5B9UL;
            number = (number ^ (number >> 27)) * 0x94D049BB133111EBUL;
            return number ^ (number >> 31);
        }
    }

    /// <summary>
    /// The key without the picks made (Choices): branches of different ways of picking that are the same state from here on (SimEngine.MergeEqualPicks,
    /// decision #443). Where the picks you made are known (MadePickAt, MadePickUsed), how far a branch matched them stays in it.
    /// </summary>
    internal long KeyApartFromChoices() => Key(withChoices: false);

    private long Key(bool withChoices)
    {
#if DEBUG
        if (_spent) throw new InvalidOperationException(SpentRead);
#endif
        // Every number that can differ between branches of one run, mixed into one key (BranchKey).
        // Passed by reference to each part's Hash: no delegate or closure for the key, which is made for every copy of the state.
        var key = new BranchKey();
        if (Forecasting) return ForecastKey(ref key, withChoices);

        if (TakenBeforeExtraTurn is { } takenBefore)
        {
            key.Add(-912);
            for (var i = 0; i < takenBefore.Count; i++) { key.Add(takenBefore[i].Taken); key.Add(takenBefore[i].OstyTaken); }
        }
        if (Payouts.Count > 0) Payouts.Hash(ref key);
        if (TickSkips.Count > 0) { key.Add(-77); TickSkips.Hash(ref key); }
        key.Add(SkippedPoisoned); key.Add(SkippedEndOfTurn); key.Add(CancelledHits);
        if (DrawRecord != null)
        {
            key.Add(DrawRecord.Count);
            // Its cost with it: a profile keeps the one its key names, unless a roll set it as it was drawn (decision #525: SimEngine.RollDrawnCost).
            KeyOrder.HashDrawRecord(DrawRecord, ref key);
            if (DrawRecord.Count > 0) key.Add((int)DrawRecord[^1].Card.Type); // Pillage reads the last one's type
        }
        // Mid-draw (between AfterCardDrawn listeners), branches that drew different cards stay apart.
        if (DrawnCard != null) key.Add(DrawnCard.Key.GetHashCode());
        if (DrawnCardLeftHand) key.Add(-7_000_001);
        if (EnergyLossWatch != 0) key.Add(-7_100_000 - EnergyLossWatch);
        if (DrawnCardId != 0) key.Add(DrawnCardId);
        // Mid-evoke (before AfterOrbEvoked), branches whose evoke hit different enemies stay apart.
        if (OrbTargets != null) { key.Add(-OrbTargets.Length - 1); foreach (var target in OrbTargets) key.Add(target); }
        // Mid-attack (before AfterAttack), branches whose hits landed differently stay apart (decision #421: its results).
        AttackResult.Hash(AttackResults, ref key);
        // What a take in the play took and what's left for the next (decision #189): a later play reads them.
        key.Add(PlayTaken); TakeMatching.Hash(ref key);
        // What the play's conditions read later (decision #190): the last attack's kill, the code's tests already asked.
        key.Add(AttackKilled ? 1 : 0); PlayTests.Hash(ref key);
        key.Add(PlayCountNow); key.Add((int)PlayResultLocation); // the card play's shape (SimEngine.DecideCardPlay)
        // What the play changed of the card in play (decision #218): its later plays are its upgraded copy's, or have the keywords added.
        if (PlayChanges.Upgrades != 0) key.Add(-1000 - PlayChanges.Upgrades);
        if (PlayChanges.Keywords.Count > 0) PlayChanges.Keywords.Hash(ref key);
        key.Add(AutoPlaysUnknown ? 1 : 0); key.Add(AutoPlayed); key.Add(DrawnTally); key.Add(Unmodelled == null ? 0 : Unmodelled.GetHashCode());
        // A card's own hook can leave the costs unknown part-way (decision #515): a branch it did that for stays apart from one it didn't.
        if (CostsUnknown != null) key.Add(CostsUnknown.GetHashCode());
        if (EnemyTurnNext >= 0) key.Add(-5_000_000 - EnemyTurnNext); // stopped in the enemies' turn for what a move set off
        MoveStoppedAt?.Hash(ref key); // stopped inside a move: where it goes on
        if (UnmodelledAtTheirTurnEnd != null || TheirTurnEndKeptApart) { key.Add(UnmodelledAtTheirTurnEnd == null ? -3 : UnmodelledAtTheirTurnEnd.GetHashCode()); key.Add(TheirTurnEndKeptApart ? 1 : 0); }
        foreach (var pick in AutoPicks) { key.Add(pick.Card.GetHashCode()); key.Add(pick.Target); } // branches that picked different cards stay apart (the check tells them apart)
        foreach (var (player, pick) in TeammateAutoPicks) { key.Add(player); key.Add(pick.Card.GetHashCode()); key.Add(pick.Target); } // a teammate's too (decision #748)
        HashChoices(ref key, withChoices);
        HashPowersAsTurnStarted(ref key);
        if (PlayPicked is { } picked) key.Add(-7_000_000 - picked);
        if (PlayHandChanges is { Count: > 0 } changes)
        {
            // By what it changes, in any order (decision #447): each card's net count, summed over a spread of its key's hash, so a pick of several cards
            // made in another order is the same hand (WithChanges gives one hand for the same nets: a card put back was always there to put back).
            ulong net = 0;
            for (var i = 0; i < changes.Count; i++) net = unchecked(net + (ulong)(long)changes[i].Count * Spread(changes[i].Card.Key.GetHashCode()));
            if (net != 0) { key.Add(-8_000_000); key.Add(unchecked((long)net)); }        }
        // Each enemy's own key, kept on it inside a run until it's changed (decision #547): shared enemies (decision #546) and ones no step changes are hashed once.
        var keep = Work != null;
        foreach (var enemy in Enemies) key.Add(enemy.KeyOf(keep));
        You.Hash(ref key);
        // Teammates (shared between branches until one changes them): a branch that differs only in a teammate stays apart. Each one's own key, kept
        // on a copy that's shared inside a run (decision #498: Work set, the run's own copies from its start, StartOfRun): most branches share their
        // teammates, and hashing them was a third of every key.
        foreach (var player in Teammates) key.Add(player.KeyOf(frozen: _teammatesShared && Work != null));
        return key.Value;
    }

    /// <summary>The powers as the players' turn started, while that turn's start runs (decision #585): a later hook there reads them.</summary>
    private void HashPowersAsTurnStarted(ref BranchKey key)
    {
        if (PowersAsTurnStarted == null) return;
        key.Add(-95 - PowersAsTurnStarted.Length);
        foreach (var (owner, powers) in PowersAsTurnStarted) { key.Add(owner); powers.Hash(ref key); }
    }

    /// <summary>The picks made (Choices: decision #437), each its point and option: branches of different options stay apart.</summary>
    private void HashChoices(ref BranchKey key, bool withChoices)
    {
        // Where the picks you made are known (the play audit's: decision #438), branches that matched them differently stay apart.
        if (MadePickAt != 0 || MadePickUsed != 0) { key.Add(-97 - MadePickAt); key.Add(MadePickUsed); }
        // Where the auto-plays the game made are held (decision #738), branches that played more or fewer of them stay apart; never in a shown prediction.
        if (MadeAutoPlays != null || MadeAutoPlayAt != 0) key.Add(-8_900_000 - MadeAutoPlayAt);
        if (!withChoices || Choices.Count == 0) return;
        key.Add(-91 - Choices.Count);
        for (var i = 0; i < Choices.Count; i++) { key.Add(Choices[i].Point); key.Add(Choices[i].Option); }
    }

    /// <summary>
    /// A projection's branch key (decision #308): only what it follows, so copies that differ in nothing else are one. What's mid-way through a step
    /// (an evoke's targets, a card being drawn) and what's unknown stay apart; HP, block, hands, draws, energy, orbs and the play's counts don't.
    /// </summary>
    private long ForecastKey(ref BranchKey key, bool withChoices)
    {
        if (DrawnCard != null) key.Add(DrawnCard.Key.GetHashCode());
        if (DrawnCardLeftHand) key.Add(-7_000_001);
        if (EnergyLossWatch != 0) key.Add(-7_100_000 - EnergyLossWatch);
        if (DrawnCardId != 0) key.Add(DrawnCardId);
        if (OrbTargets != null) { key.Add(-OrbTargets.Length - 1); foreach (var target in OrbTargets) key.Add(target); }
        AttackResult.Hash(AttackResults, ref key);
        key.Add(Unmodelled == null ? 0 : Unmodelled.GetHashCode());
        if (EnemyTurnNext >= 0) key.Add(-5_000_000 - EnemyTurnNext);
        MoveStoppedAt?.Hash(ref key); // stopped inside a move: where it goes on
        if (UnmodelledAtTheirTurnEnd != null || TheirTurnEndKeptApart) { key.Add(UnmodelledAtTheirTurnEnd == null ? -3 : UnmodelledAtTheirTurnEnd.GetHashCode()); key.Add(TheirTurnEndKeptApart ? 1 : 0); }
        HashChoices(ref key, withChoices);
        HashPowersAsTurnStarted(ref key);
        if (FollowsEnemyHp) { key.Add(-96); foreach (var enemy in Enemies) key.Add(enemy.Hp); }
        // Where a death is followed (decision #909), a block that stops the hit that kills keeps its branch apart.
        if (FollowsEnemyHp && DiesForCertain != null) { key.Add(-98); foreach (var enemy in Enemies) key.Add(enemy.Block); }
        if (KeepsAutoPlaysApart)
        {
            key.Add(-97); key.Add(AutoPlaysUnknown ? 1 : 0); key.Add(AutoPlayed);
            foreach (var pick in AutoPicks) { key.Add(pick.Card.GetHashCode()); key.Add(pick.Target); }
            foreach (var (player, pick) in TeammateAutoPicks) { key.Add(player); key.Add(pick.Card.GetHashCode()); key.Add(pick.Target); }
        }
        foreach (var enemy in Enemies) enemy.ForecastHash(ref key);
        You.ForecastHash(ref key);
        foreach (var player in Teammates) player.ForecastHash(ref key);
        return key.Value;
    }
}

/// <summary>
/// A branch key being made (SimState.Key, decisions #197, #627): the numbers that can differ between branches of one run, combined in
/// order, each by xxHash64's round (the number times one odd constant added in, rotated, times another), and what's combined mixed
/// once as the key is read (MurmurHash3's 64-bit finalizer). A difference anywhere in a number reaches every bit: the rotation brings
/// a high bit's difference down for the next multiply to spread, so a difference only in high bits doesn't stay there, and two in a
/// row don't cancel (an HP past 0 is a negative number: every high bit set), as they did combined plainly (FNV-1a over whole numbers).
/// </summary>
public struct BranchKey
{
    private const ulong Start = 14695981039346656037UL;
    private const ulong Odd = 0x9E3779B97F4A7C15UL;
    /// <summary>xxHash64's second prime: each number is multiplied by it before it's added in.</summary>
    private const ulong Multiplier = 0xC2B2AE3D27D4EB4FUL;

    private ulong _hash;
    private bool _started;

    public void Add(long value)
    {
        if (!_started) { _hash = Start; _started = true; }
        unchecked { _hash = BitOperations.RotateLeft(_hash + (ulong)value * Multiplier, 31) * Odd; }
    }

    /// <summary>The key: what's combined, mixed once (MurmurHash3's fmix64), so its last numbers reach every bit too.</summary>
    public readonly long Value => unchecked((long)Mix(_started ? _hash : Start));

    /// <summary>MurmurHash3's fmix64: every input bit changes about half the output bits.</summary>
    private static ulong Mix(ulong number)
    {
        unchecked
        {
            number ^= number >> 33;
            number *= 0xFF51AFD7ED558CCDUL;
            number ^= number >> 33;
            number *= 0xC4CEB9FE1A85EC53UL;
            number ^= number >> 33;
            return number;
        }
    }
}

/// <summary>
/// The branch key's parts that are lists in any order (decision #629): sorted where the key is made, on the stack (a list past
/// <see cref="OnStack"/> on the heap), so a key makes nothing for them. Each is the order a LINQ sort gave before (stable: equal sort
/// keys stay in their list's order), so the key is the same number.
/// </summary>
internal static class KeyOrder
{
    /// <summary>The longest list sorted on the stack: a hand holds ten cards, a play draws a few.</summary>
    internal const int OnStack = 32;

    /// <summary>A hand list's cards (SimPlayer.AutoHand, UnplayableHand) by what each is (its key's digest), in any order: each card key's hash.</summary>
    internal static void HashHand(List<SimHandCard> cards, ref BranchKey key)
    {
        var count = cards.Count;
        Span<long> digests = count <= OnStack ? stackalloc long[OnStack] : new long[count];
        Span<int> hashes = count <= OnStack ? stackalloc int[OnStack] : new int[count];
        for (var i = 0; i < count; i++)
        {
            var cardKey = cards[i].Key;
            var place = i;
            for (; place > 0 && digests[place - 1] > cardKey.Digest; place--)
            {
                digests[place] = digests[place - 1];
                hashes[place] = hashes[place - 1];
            }
            digests[place] = cardKey.Digest;
            hashes[place] = cardKey.GetHashCode();
        }
        for (var i = 0; i < count; i++) key.Add(hashes[i]);
    }

    /// <summary>
    /// The cards that act when exhausted (SimPlayer.ExhaustingInHand), in any order: by energy, type, how many times, whether it's Ethereal and replays, each one's
    /// energy and the rest in one number (ExhaustingCard.Kind), and its replays where it has some.
    /// </summary>
    internal static void HashExhausting(List<ExhaustingCard> cards, ref BranchKey key)
    {
        var count = cards.Count;
        Span<int> order = count <= OnStack ? stackalloc int[OnStack] : new int[count];
        for (var i = 0; i < count; i++)
        {
            var place = i;
            for (; place > 0 && Compare(cards[order[place - 1]], cards[i]) > 0; place--) order[place] = order[place - 1];
            order[place] = i;
        }
        for (var i = 0; i < count; i++)
        {
            var exhausting = cards[order[i]];
            key.Add(exhausting.Energy); key.Add(exhausting.Kind);
            if (exhausting.Replays != 0) key.Add(exhausting.Replays);
        }
    }

    private static int Compare(ExhaustingCard first, ExhaustingCard second)
    {
        var compared = first.Energy.CompareTo(second.Energy);
        // By their numbers: an enum's own CompareTo boxes.
        if (compared == 0) compared = ((int)first.Type).CompareTo((int)second.Type);
        if (compared == 0) compared = first.Kind.CompareTo(second.Kind); // their times, then whether they're Ethereal
        return compared == 0 ? first.Replays.CompareTo(second.Replays) : compared;
    }

    /// <summary>The cards drawn so far in a draw (SimState.DrawRecord), in any order: each one's key's hash with its cost.</summary>
    internal static void HashDrawRecord(List<(SimDrawCard Card, int Id)> drawn, ref BranchKey key)
    {
        var count = drawn.Count;
        Span<int> hashes = count <= OnStack ? stackalloc int[OnStack] : new int[count];
        hashes = hashes[..count];
        for (var i = 0; i < count; i++) hashes[i] = unchecked(drawn[i].Card.Key.GetHashCode() * 31 + (drawn[i].Card.LocalCost ?? -1) + (SimState.WasPlayedAsDrawn(drawn[i].Id) ? 7919 * (drawn[i].Id + 1) : 0));
        hashes.Sort();
        foreach (var cardHash in hashes) key.Add(cardHash);
    }
}

/// <summary>
/// What one simulation costs, the same on every machine (the performance tests limit these, not time), and what bounds it: the
/// shared memory cap, cancellation, and the background gate (SimJob). One run is one thread: plain fields, apart from the
/// shared count of states held.
/// </summary>
internal sealed class SimWork
{
    /// <summary>
    /// States all searches may hold at once (decision #107): about 2 KB each, so a few hundred MB. Past it, a search holding at
    /// least MinCapped stops where it is (SimOutcome.Truncated); smaller ones carry on (they're cheap, and a big one is the cause).
    /// </summary>
    public const long MaxHeldStates = 150_000;
    public const long MinCapped = MaxHeldStates / 8;

    /// <summary>
    /// Copies one search may make (decision #107): a guard against a search that holds little but runs on and on (a chain inside
    /// one step that branches on every branch: Beacon of Hope sharing block with Juggernaut on three or four players). About 15 s
    /// of one core; past it the search stops where it is, as at the memory cap. The heaviest fights in the tests make well under a
    /// million.
    /// </summary>
    public const long MaxCopies = 3_000_000;
    /// <summary>This search's work cap (MaxCopies; tests set their own).</summary>
    public long CopyCap = MaxCopies;
    /// <summary>
    /// Steps one search may take (decision #676), the work cap's other half: a search can run on and on with few copies, each step a card's play
    /// inside another's (The Devil auto-playing ten cards off an unordered draw pile, every order of them a play after a play: about three steps a
    /// copy, nine million steps and two minutes before the copies' cap stopped it, in the 2026-12-08 dev review). About 10 s of one core at that
    /// rate; past it the search stops where it is, as at the copies' cap. The heaviest fights in the tests take under a hundred, The Fool's report's
    /// play about 1,500.
    /// </summary>
    public const int MaxSteps = 1_000_000;
    /// <summary>This search's step cap (MaxSteps; tests set their own).</summary>
    public int StepCap = MaxSteps;
    /// <summary>
    /// Branches one search may walk to merge its ways of picking (decision #902: EqualPicks), the work cap's third part: that work is neither a step nor a
    /// copy, and before it was one walk it took a minute at the other two's caps with nothing to stop it. Lost Lute's play walks
    /// 93,034 at its million steps, a teammate's Stampede twice from eight kinds of Attack 2,527, most searches none; ten times the most.
    /// </summary>
    public const long MaxWalked = 1_000_000;
    /// <summary>This search's walk cap (MaxWalked; tests set their own).</summary>
    public long WalkCap = MaxWalked;
    /// <summary>Branches walked to merge ways of picking, summed over the walks.</summary>
    public long Walked;

    /// <summary>One more walk over <paramref name="branches"/> branches is counted; false past the cap (it isn't taken).</summary>
    public bool WalksOn(int branches) => (Walked += branches) <= WalkCap;

    /// <summary>Which cap stopped the search ("the memory cap", "the work cap"), or null.</summary>
    public string? CapHit;
    /// <summary>
    /// Follow every order of an auto-play off a pile, even where the plays commute (decision #679: SimEngine.AutoPlayInAnyOrder): the other side of the
    /// tests that hold the one branch per set of cards to every order's outcome. Never set in the game.
    /// </summary>
    public bool EveryOrder;
    private static long _heldEverywhere;

    /// <summary>The states every search holds now (the cap's count).</summary>
    public static long HeldEverywhere => Interlocked.Read(ref _heldEverywhere);

    /// <summary>Steps applied to the branch set (each hit, orb, block gain, the enemy turn).</summary>
    public int Steps;
    /// <summary>Branches stepped, summed over steps.</summary>
    public int Stepped;
    /// <summary>State copies (most of the cost: every random outcome is a copy).</summary>
    public int Copies;
    /// <summary>The most copies one step made.</summary>
    public int MaxStepCopies;
    /// <summary>The most states this search held at once.</summary>
    public int PeakHeld;
    /// <summary>A cap of this search's own (tests): it stops once it holds more states than this.</summary>
    public long? OwnCap;
    private int _stepStart;
    private long _held;
    /// <summary>The states this search holds now (0 once it's over).</summary>
    public long Held => _held;

    /// <summary>Cancelled when the board changes (SimJob): checked at every step.</summary>
    public CancellationToken Cancel;
    /// <summary>Called once, at the start of the first step after HeavyAt copies (SimJob: waits for a background turn).</summary>
    public Action? OnHeavy;
    public long HeavyAt = long.MaxValue;

    /// <summary>A new step starts (BranchSet).</summary>
    public void StartStep()
    {
        Cancel.ThrowIfCancellationRequested();
        if (OnHeavy != null && Copies >= HeavyAt)
        {
            var heavy = OnHeavy;
            OnHeavy = null;
            heavy();
        }
        EndStep();
        _stepStart = Copies;
    }

    public void EndStep() => MaxStepCopies = Math.Max(MaxStepCopies, Copies - _stepStart);

    /// <summary>This search holds <paramref name="states"/> states now; false when that's past the cap (the search stops).</summary>
    public bool Hold(int states)
    {
        PeakHeld = Math.Max(PeakHeld, states);
        var total = Interlocked.Add(ref _heldEverywhere, states - _held);
        _held = states;
        var ok = OwnCap is { } own ? states <= own : total <= MaxHeldStates || states < MinCapped;
        if (!ok) CapHit ??= "the memory cap";
        return ok;
    }

    /// <summary>
    /// The memory cap asked part-way through a step (decision #676): false (the search stops) when <paramref name="more"/> states made inside the step
    /// so far (a chain's results, a nested branch set's: an auto-played card's play), beside what the search held at its last count (Hold), would be
    /// past the cap. Only the branch set of the search's own step counts what it holds (Hold); a step that branched inside one branch (The Fool's
    /// auto-plays, one of them auto-playing ten cards off the draw pile: 190,614 states made inside one branch's step) was seen only once it was over.
    /// </summary>
    public bool Room(int more)
    {
        var states = _held + more;
        PeakHeld = Math.Max(PeakHeld, (int)Math.Min(int.MaxValue, states));
        var ok = OwnCap is { } own ? states <= own : HeldEverywhere + more <= MaxHeldStates || states < MinCapped;
        if (!ok) CapHit ??= "the memory cap";
        return ok;
    }

    /// <summary>The states a step makes inside one branch before the memory cap is asked part-way (Room): fewer cost nothing to hold, and most steps make one.</summary>
    public const int RoomAskedFrom = 256;

    /// <summary>The search is over: what it held is free for the others.</summary>
    public void Release()
    {
        Interlocked.Add(ref _heldEverywhere, -_held);
        _held = 0;
    }
}

/// <summary>One hit of an enemy's attack intent: its base damage (AttackIntent.DamageCalc) and, per player id, the captured terms.</summary>
public sealed record IntentHit(decimal Base)
{
    public IReadOnlyDictionary<int, CapturedTerms>? Captured { get; init; }

    /// <summary>
    /// The property of its monster its damage is (AttackIntent.DamageCalc returning it: Waterfall Giant's SteamEruptionDamage), under its key in
    /// the enemy's fields (MoveStoreAction): once a move of its own set it in a projection, the hit's base is that value, else <see cref="Base"/>
    /// (decision #337). Null for any other damage.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? BaseFrom { get; init; }

    /// <summary>
    /// The power of its own its damage adds (The Forgotten's Dread: 13 plus its Dexterity), with its amount when <see cref="Base"/> was read: in a
    /// projection the hit's base is <see cref="Base"/> less that, plus the power as it stands then (decision #344). Null for any other damage.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public PowerId? BasePower { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int BasePowerAtRead { get; init; }
    public CapturedTerms TermsOn(int player) => Captured != null && Captured.TryGetValue(player, out var terms) ? terms : CapturedTerms.None;
}

/// <summary>
/// Where an enemy's move stopped for what one of its steps or hits set off (SimState.HasPending), to go on from once that has run (SimEngine.RunMove):
/// the step at each depth of the tests it's inside (<paramref name="Path"/>, outermost first, the last the step to go on with), the attack's next hit
/// when it stopped inside one (<paramref name="NextHit"/>, -1: none), the tests the move asked as it started, and what its hits landed on you so far
/// (Incoming Damage's breakdown). Stopped inside a hit on every living player (<see cref="InsideTheHit"/>), the hit goes on with the player at
/// <see cref="NextPlayer"/> in player order (one past the last: only the hit's deaths are left), the deaths of the damage it's inside waiting for
/// its end (<see cref="OuterDeaths"/>: SimState.DeathsAwaitingTheirDamage as it started) and its own so far (<see cref="HitDeaths"/>). Made once as
/// the move stops and never changed, its parts read-only: the branches that go on from it share it.
/// </summary>
internal sealed record MovePlace(ImmutableArray<int> Path, int NextHit, IReadOnlyDictionary<WhenAction, bool?>? AskedAtStart, int Landed, int HitsLanded)
{
    /// <summary>
    /// The steps the move was running (decision #935): its next move set since (a Test Subject your Thorns killed: its respawn) takes their place on the
    /// enemy, never in the move under way. Not in the key: the enemy moving and its place say which they are.
    /// </summary>
    internal IReadOnlyList<SimAction> Steps { get; init; } = Array.Empty<SimAction>();

    /// <summary>It stopped inside a hit on every living player, between two of its targets or before its deaths (NextHit the hit it's inside).</summary>
    internal bool InsideTheHit { get; init; }
    /// <summary>Inside a hit (InsideTheHit): the next player it lands on, by their place in player order.</summary>
    internal int NextPlayer { get; init; }
    /// <summary>Inside a hit (InsideTheHit): the deaths a damage it's inside brought, waiting for that damage's end (a bit per player).</summary>
    internal int OuterDeaths { get; init; }
    /// <summary>Inside a hit (InsideTheHit): the players it has killed so far, waiting for its end (a bit per player).</summary>
    internal int HitDeaths { get; init; }

    /// <summary>
    /// The attack it stopped inside (its BeforeAttack told of it as it started), told of again as it goes on (AfterAttack): made once for the attack
    /// (decision #773). Null where it stopped outside an attack. Immutable, so the branches that go on from the place share it; not in the key, as the
    /// state's CurrentAttack and the enemy moving say which attack it is.
    /// </summary>
    internal AttackInfo? Attack { get; init; }

    /// <summary>The tests a move asked as it started, made read-only for the place that keeps them (null: none).</summary>
    internal static IReadOnlyDictionary<WhenAction, bool?>? Frozen(Dictionary<WhenAction, bool?>? asked) =>
        asked?.ToFrozenDictionary(ReferenceEqualityComparer.Instance);

    /// <summary>Into a branch key: where the move goes on (what it landed on you is the breakdown's).</summary>
    internal void Hash(ref BranchKey key)
    {
        key.Add(-6_000_000 - Path.Length);
        foreach (var index in Path) key.Add(index);
        key.Add(NextHit);
        if (!InsideTheHit) return;
        key.Add(-6_100_000 - NextPlayer);
        key.Add(OuterDeaths);
        key.Add(HitDeaths);
    }
}

/// <summary>A power its own hook took off its owner (SimState.RemovedByItsHook), with the amount it had.</summary>
public sealed record RemovedPower(int Owner, PowerId Power, int Amount)
{
    /// <summary>Which of an instanced power's copies it was (0: the power's one instance).</summary>
    public int Copy { get; init; }
    /// <summary>Its owner's fields before it went, where a copy's own values are kept (ReadModel.CopyFieldKey).</summary>
    public NamedCounts Fields { get; init; } = NamedCounts.Empty;
}
