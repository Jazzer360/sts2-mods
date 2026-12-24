using System.Reflection;
using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// Branches merge when their keys match (SimState.Key, decision #107), so a field the key leaves out is one two branches can
/// differ in and still merge, the first one's value winning. Every field of the state, its players, enemies and orbs is changed
/// here one at a time on a copy: the key must change, or the field is listed below with why it may stay out. A new field fails
/// until it's in the key or on the list.
/// </summary>
public class SimKeyCoverageTests
{
    private const string Constant = "never differs between branches of one run (read from the game, or set once)";
    private const string SetByAMove = "read from the game once; a move its powers' code sets (SetMoveStep: SimEngine.SetMove) changes it with Hits and Hp (its revive), which are in the key";
    private const string Merged = "a per-play result merged on purpose: the guarantee keeps the smallest, the possibility the largest (MergeResults)";
    private const string Scratch = "the engine's scratch inside one step: set and cleared before branches are compared";
    private const string Bookkeeping = "how the search is run, not what happened";

    /// <summary>Fields that may stay out of the key: "Type.Field" and why.</summary>
    private static readonly Dictionary<string, string> NotKeyed = new()
    {
        // The search itself.
        ["SimState.Weight"] = "the branch's share of the rolls: identical branches add theirs when they merge",
        ["SimState.Log"] = Bookkeeping, ["SimState.Work"] = Bookkeeping, ["SimState.ListenerCache"] = Bookkeeping, ["SimState.ListenersCheckedAt"] = Bookkeeping,
        ["SimPlayer.ListenerStamp"] = Bookkeeping, ["SimEnemy.ListenerStamp"] = Bookkeeping,
        ["SimState._teammatesShared"] = Bookkeeping, ["SimPlayer._orbsShared"] = Bookkeeping, ["SimState._playShared"] = Bookkeeping, ["SimState._boardShared"] = Bookkeeping,
        ["SimState._board"] = "the board's own facts (decision #767): its fields are changed one by one here (BoardFacts.*)",
        ["SimState._play"] = "the card play in progress (decision #527): its fields are changed one by one here (PlayInProgress.*)",
#if DEBUG
        ["SimState._spent"] = "the test switch's mark of a state a roll rolled from once its last option had it (SimState.Branch, the Debug build only): never a branch's",
        ["SimState._spentInto"] = "the copy that took a spent state's place (SimState.Branch's test switch, the Debug build only): never a branch's",
#endif
        ["SimPlayer._frozenKey"] = "the key itself, kept on a teammate shared inside a run (decision #498: SimPlayer.KeyOf)",
        ["SimEnemy._alsoHeldBy"] = "how many copies of a state inside a run hold an enemy (decisions #545, #546: SimEnemy.Shared), the same whichever holds it",
        ["SimEnemy._keptKey"] = "the key itself, kept on an enemy inside a run until it changes (decision #547: SimEnemy.KeyOf)",
#if DEBUG
        ["SimEnemy._retired"] = "the test switch's mark of an enemy a state put a copy in place of (SimState.MutableEnemy, the Debug build only): never a branch's",
#endif
        // Decision #313: only a potion's use changes it, on every branch at once as the use starts (RemoveBeforeUse), so no two branches differ in it.
        ["SimPlayer.Character"] = "the same in every branch: the player's character is read from the board and fixed for the fight (decision #694)",
        ["SimPlayer.PotionSlots"] = "the same in every branch: the belt's slots are read from the board and nothing in a fight changes them",
        ["SimState.FollowsEnemyHp"] = "the same in every branch of a run: a projection sets it on its start and clears it on every branch at once (decision #571)",
        ["SimState.DiesForCertain"] = "the same in every branch of a run: a projection's second pass sets it on its start (decision #909)",
        ["SimState.ListenersOfSkipsUnknown"] = "the same in every branch of a run: the forecast audit's projection sets it on its start (decision #867)",
        ["SimState.KeepsAutoPlaysApart"] = "the same in every branch of a run: a held projection sets it on its start and clears it on every branch it keeps at once (decision #588)",
        ["SimState.EnemyIdsFrom"] = "only a projection's branch without a creature there by a chance has it, and the creature it lacks tells it apart already (decision #601)",
        ["SimState.CardPlaysStarted"] = "a card play's identity within the run (SimCardPlay.Serial): what a model binds is keyed by it, and every bound entry is scratch",
        // Read from the game once and never changed.
        ["BoardFacts.Vars"] = Constant, ["BoardFacts.Fractions"] = Constant, ["BoardFacts.TurnNumber"] = Constant, ["BoardFacts.RoundNumber"] = Constant, ["BoardFacts.TeammateTurnNumbers"] = Constant, ["SimState.Dread"] = Constant, ["SimState.HeldOpenByTheDead"] = Constant, ["SimState.RemovedByItsHook"] = Scratch, ["SimState.PerformingMove"] = "the engine's scratch around a move: held across steps only while the move is stopped (SimState.MoveStoppedAt and EnemyTurnNext, both keyed, name it)", ["SimState.AttackingPlayer"] = Scratch, ["SimState.AttackingOsty"] = Scratch, ["SimState.PlayersHitTogether"] = Scratch, ["SimState.DeathsAwaitingTheirDamage"] = "the engine's scratch around a damage: held across steps only while a move is stopped inside a hit on every player (SimState.MoveStoppedAt, keyed, holds them: MovePlace.HitDeaths)", ["SimState.DamagesRunning"] = Scratch, ["SimState.EnemiesActing"] = Scratch, ["SimState.PoisonedAtTheirTurnStart"] = Scratch, ["BoardFacts.MainRules"] = Constant, ["BoardFacts.History"] = Constant, ["BoardFacts.Titles"] = Constant, ["BoardFacts.TeammatesBeforeMe"] = Constant,
        ["SimEnemy.Name"] = Constant, ["SimEnemy.Monster"] = Constant, ["SimEnemy.Hittable"] = Constant, ["SimEnemy.SetMoves"] = Constant,
        ["SimEnemy.StartedAlive"] = Constant, ["SimEnemy.AddedBy"] = "set as a creature a death adds joins, beside its Id (in the key), and never changed",
        ["SimEnemy.Intent"] = SetByAMove, ["SimEnemy.TeammateHits"] = SetByAMove, ["SimEnemy.Move"] = SetByAMove,
        ["SimEnemy.Poison"] = "the game's preview of its next poison tick as the board was read, for the play check: the simulator never changes it (SimEngine.PoisonPreview is its own: decision #558)", ["SimEnemy.DeathSetsOffFatal"] = Constant,
        ["SimPlayer.SlotOnFirstChannel"] = Constant,
        ["SimPlayer.OstyShields"] = Constant, ["SimPlayer.FairyHeal"] = Constant,
        ["SimPlayer.MadeCards"] = Constant, ["SimPlayer.MadeAfflicted"] = Constant, ["SimEnemy.Spawns"] = Constant, ["SimPlayer.Cards"] = Constant,
        // Per-play results, merged.
        ["SimState.PlayHpReached"] = Merged, ["SimState.PlayHpLosses"] = Merged, ["SimState.PlayHpLost"] = Merged,
        ["SimState.Fired"] = Merged, ["SimState.FiredAny"] = Merged, ["SimState.Flashed"] = Merged, ["SimState.FlashedAny"] = Merged, ["SimState.PowersLanded"] = Merged,
        ["SimState.BoardCountUsed"] = "diagnostics only (decision #675): a logged count the branch took at the board's number, for the audits to count; nothing shown reads it, and a merge keeps either branch's",
        // Inside one step only.
        ["SimState.IndirectNow"] = Scratch, ["SimState.EtherealNow"] = Scratch, ["SimState.PowerCardSource"] = Scratch, ["PlayInProgress.Play"] = Scratch, ["SimState.AttackSerial"] = Scratch,
        ["SimState.CurrentAttack"] = Scratch, ["SimState.CurrentHit"] = Scratch, ["SimState.EnemyTurnNow"] = Scratch, ["SimState.SideEnding"] = Scratch, ["SimState.SideStarting"] = Scratch, ["SimState.ExtraTurnPlayers"] = "the same in every branch: the board's, or a projection's as an extra turn starts, and cleared on every branch at once as its end has run (decision #927)",
        ["SimState.HandLeftOut"] = "the same in every branch of a search: set as a projection's next turn starts, never in a card's simulation (decision #306)",
        ["SimState.EndOfTurnNow"] = Scratch, ["SimState.Bound"] = Scratch, ["SimState.Pending"] = Scratch, ["SimState.AttackDealt"] = Scratch, ["SimState.ArrowAwayAt"] = Scratch,
        ["SimState._enemyHpLessUnfollowed"] = Scratch,
        ["SimState._hpRangeAskedAround"] = Scratch,
        ["SimState.MadeAutoPlays"] = "the same on every branch of a run while the play runs: the cards the game shows auto-played inside it, given at its start (decision #738), and null on every branch once it's over; where each branch is in them is keyed (MadeAutoPlayAt)",
        ["BoardFacts.MadePicks"] ="the same on every branch of a run: the picks the game shows you made, given at its start (decision #438); where each branch is in them is keyed (MadePickAt, MadePickUsed)",
        ["PlayInProgress.PickedCost"] = "the same on every branch of a play: its cost change on its pick from a pile, set before the take that uses it (decision #437)",
        ["PlayInProgress.HandChangesBy"] = "the same on every branch of a card play: the serial of the one keeping PlayHandChanges, set as its first play starts (decision #440)",
        ["PlayInProgress.FromAutoHand"] = "the same on every branch of a card play: the card it took from the hand an end-of-turn pick takes from, set as it starts (decision #606)",
        ["SimState.EventCard"] = Scratch, ["SimState.EventPool"] = Scratch, ["SimState.PlayEvents"] = Scratch, ["PlayInProgress.Logged"] = Scratch,
        ["SimState.DrawRecord"] = "in the key while it's set (as a set: decision #120); null between steps",
        ["SimState.OrbTargets"] = "in the key while it's set (an evoke's targets until AfterOrbEvoked); null between steps",
        ["SimState.FirstHits"] = "the damage-formula audit's first hit on each enemy: the outcome keeps it only when every branch has the same",
        // Display logs: the first merged branch's breakdown is shown (Incoming Damage's own run).
        ["SimState.EndOfTurnBlock"] = "Incoming Damage's breakdown: the first merged branch's", ["SimState.Blockable"] = "Incoming Damage's breakdown",
        ["SimState.Unblockable"] = "Incoming Damage's breakdown", ["SimState.EndOfTurnDamage"] = "Incoming Damage's breakdown",
        ["SimState.BlockAtEnemyTurn"] = "your block as the enemy turn starts: Block itself is in the key",
        ["SimEnemy.HpAtTurnEnd"] = "a copy of Hp taken once your end of turn is over (Hp is in the key)",
        ["SimEnemy.HpLossNotFollowed"] = "a projection's HP loss it didn't follow (decision #848): branches that differ only there are one, the merged one keeping the most either lost (SimState.MergeResults, SimEngine.Certain)",
        ["SimEnemy.UnblockedAtTurnEnd"] = "a copy of UnblockedInstances taken once your end of turn is over (that is in the key)",
        ["SimEnemy.DeathHandled"] = "follows Hp: a dead enemy's death is handled in the same step",
        ["SimEnemy.KilledInDamage"] = "the engine's scratch: read only while the damage that killed it runs (SimState.DamagesRunning), and its death is told in the same step",
        ["SimEnemy.DeathBeingTold"] = "the engine's scratch: set and cleared around the AfterDeath its death tells, whose hooks never branch (ReadModel.RunHere), and held through the drain of what was raised with the creatures its death adds until the last has joined (SimEngine.DrainPending), set on its one state before the drain branches and cleared on every branch at the same place, so no two branches keyed while it's set differ in it",
        ["SimEnemy.StunnedThisTurn"] = "follows Stunned, which is in the key",
        ["SimEnemy.InSlot"] = "as the adapter read the board, or the slot a joining creature's code puts it in (decision #416), the same on every branch where it joined: never different between branches of one run",
        ["SimEnemy.MaxHp"] = "as the adapter read the board, or a joining creature's HP, changed only by a move's SetMaxHp (decision #417), which every branch where the move ran runs alike: its HP, which is keyed, differs first",
        ["SimEnemy.Escaped"] = "set with its HP at 0 and its death handled (decision #417), both keyed: nothing the simulator runs reads it",
        ["BoardFacts.EncounterSlots"] = "the encounter's slots, forgotten as a creature joins: the branches that differ there differ in their enemies too",
        ["SimEnemy.Rules"] = "fixed during a run, shared by every branch: the adapter's read of its move rules (decision #307)",
        ["SimEnemy.CanTransitionAway"] = "changes only with its next move (a stun, a hook setting it: decision #427), whose id is keyed (NextMoveId) or whose stun is (Stunned), and as that move is made (decision #829), which every branch at the same point of the enemy turn (EnemyTurnNext, keyed) has done alike, a stunned one marking it (StunMade, keyed)",
    };

    private static SimState Board()
    {
        var state = new SimState
        {
            Enemies = { new SimEnemy { Id = 0, Name = "E0", Hp = 30, Hits = new() { 5 } } },
            You = { Hp = 40, Orbs = { new SimOrb { Kind = OrbKind.Frost, Passive = 2, Evoke = 5 } }, AutoHand = new() { new SimHandCard { Id = 3 } },
                  Draw = new SimDrawPile() },
        };
        state.Teammates.Add(new SimPlayer { Hp = 30, Orbs = { new SimOrb { Kind = OrbKind.Lightning, Passive = 3, Evoke = 8 } } });
        return state;
    }

    private static IEnumerable<FieldInfo> FieldsOf(Type type) =>
        type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).Where(field => !field.Name.Contains("k__BackingField") && !BacksAProperty(type, field));

    /// <summary>
    /// A field that holds one of its type's properties (SimEnemy's: decision #545, `_hp` for Hp), checked through its property, whose name it's listed
    /// under, so a change goes through the property's own code.
    /// </summary>
    private static bool BacksAProperty(Type type, FieldInfo field) =>
        field.Name.Length > 1 && field.Name[0] == '_' && PropertiesOf(type).Any(property => property.Name == char.ToUpperInvariant(field.Name[1]) + field.Name[2..]);

    /// <summary>The properties a field of its own holds (SimEnemy's), each checked as a field is.</summary>
    private static IEnumerable<PropertyInfo> PropertiesOf(Type type) =>
        type.GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
            .Where(property => property.CanWrite && property.GetIndexParameters().Length == 0
                && type.GetField("_" + char.ToLowerInvariant(property.Name[0]) + property.Name[1..], BindingFlags.Instance | BindingFlags.NonPublic) != null);

    /// <summary>A field, or a property over a field of its own, to read and change.</summary>
    private sealed record Member(string Name, Type Type, Func<object, object?> Get, Action<object, object?> Set);

    private static IEnumerable<Member> MembersOf(Type type) =>
        FieldsOf(type).Select(field => new Member(field.Name, field.FieldType, field.GetValue, field.SetValue))
            .Concat(PropertiesOf(type).Select(property => new Member(property.Name, property.PropertyType, property.GetValue, property.SetValue)));

    /// <summary>The value changed, or null when this test doesn't know how to change a field of that type.</summary>
    private static object? Changed(object? original, Type type)
    {
        if (type == typeof(int)) return (int)original! == int.MaxValue ? 5 : (int)original! + 7;
        if (type == typeof(int?)) return original is int value ? value + 7 : 3;
        if (type == typeof(long)) return (long)original! + 7;
        if (type == typeof(double)) return (double)original! + 0.5;
        if (type == typeof(bool)) return !(bool)original!;
        if (type == typeof(bool?)) return original is bool holds ? !holds : true;
        if (type == typeof(string)) return (string?)original + "x";
        if (type.IsEnum) return Enum.ToObject(type, Convert.ToInt32(original) + 1);
        if (type == typeof(PowerSet)) return ((PowerSet)original!).With(new PowerId("ProbePower"), amount: 3);
        if (type == typeof((int Owner, PowerSet Powers)[])) return ((original as (int Owner, PowerSet Powers)[]) ?? Array.Empty<(int, PowerSet)>()).Append((Who.You, PowerSet.Empty.With(new PowerId("ProbePower"), amount: 3))).ToArray();
        if (type == typeof(RelicSet)) return ((RelicSet)original!).With(new RelicId("ProbeRelic"), amount: 3);
        if (type == typeof(NamedCounts)) return ((NamedCounts)original!).Add("Probe", delta: 3);
        if (type == typeof(SimState.CardChanges)) return (SimState.CardChanges)original! with { Upgrades = ((SimState.CardChanges)original!).Upgrades + 1 };
        if (type == typeof(List<int>)) return ((List<int>?)original ?? new()).Append(9).ToList();
        if (type == typeof(int[])) return ((int[]?)original ?? Array.Empty<int>()).Append(9).ToArray();
        if (type == typeof(IReadOnlyList<SimChoice>)) return new List<SimChoice>((IReadOnlyList<SimChoice>)original!) { new(Point: 7, Option: 1, Options: 2) };
        if (type == typeof(List<SimPick>)) return new List<SimPick>((List<SimPick>)original!) { new(Card: new HandCardKey("Probe", Digest: 1), Target: 0) };
        if (type == typeof(List<SimTeammatePick>))
            return new List<SimTeammatePick>((List<SimTeammatePick>)original!) { new(Player: Who.Teammate(0), new SimPick(Card: new HandCardKey("Probe", Digest: 1), Target: 0)) };
        if (type == typeof(List<ExhaustingCard>)) return new List<ExhaustingCard>((List<ExhaustingCard>)original!) { new(HandCard: 7, Energy: 2, SimCardType.Skill, SimExhaustTimes.PlayCount) };
        if (type == typeof(List<TurnEndCard>)) return new List<TurnEndCard>((List<TurnEndCard>)original!) { new("Burn", "Burn", Amount: 2) };
        if (type == typeof(List<SimHandCard>)) return new List<SimHandCard> { new() { Id = 5, Name = "Probe" } }; // another card (another copy of the same is the same hand)
        if (type == typeof(List<SimOrb>)) return new List<SimOrb> { new() { Kind = OrbKind.Dark, Passive = 6, Evoke = 6 } };
        if (type == typeof(SimPileAutoPlays)) return original is SimPileAutoPlays { Listed: not null } ? null : new SimPileAutoPlays(new[] { "probe" }) { Listed = new SimListedCards(new[] { 9 }, Array.Empty<SimDrawGroup>(), Left: 1) };
        if (type == typeof(SimUnseenCards)) return new SimUnseenCards(((SimUnseenCards?)original)?.Cards ?? Array.Empty<SimUnseenCard>()) { Others = (((SimUnseenCards?)original)?.Others ?? 0) + 3 };
        if (type == typeof(SimExhaustList)) return new SimExhaustList(new List<SimExhaustedCard>(((SimExhaustList?)original)?.Cards ?? Array.Empty<SimExhaustedCard>()) { new(new SimDrawCard("probe")) });
        if (type == typeof(SimTakenCards)) return new SimTakenCards(new[] { new[] { new SimDrawGroup(new SimDrawCard("probe"), Count: 2) } }, Around: null);
        if (type == typeof(SimDrawPile)) return new SimDrawPile { Rest = { new SimDrawGroup(new SimDrawCard("probe"), Count: 2) } };
        if (type == typeof(SimDrawCard)) return new SimDrawCard("probe");
        if (type == typeof(IReadOnlyList<(int Taken, int OstyTaken)>))
            return new List<(int, int)>((IReadOnlyList<(int Taken, int OstyTaken)>?)original ?? Array.Empty<(int, int)>()) { (3, 1) };
        if (type == typeof(IReadOnlyList<SimLastPlay>))
            return new[] { new SimLastPlay(new HistoryQuery(HistoryKind.CardPlayFinished, HistoryScope.LastPlayerTurn, HistoryWhose.Owner), new SimReplay(Card: null, "probe"), SimReplay.None) };
        if (type == typeof(IReadOnlyList<SimReplayAhead>)) return new[] { new SimReplayAhead(new SimHandCard { Id = 7 }, SimReplay.None) };
        if (type == typeof(IReadOnlyList<SimDrawCard>)) return new List<SimDrawCard>((IReadOnlyList<SimDrawCard>?)original ?? Array.Empty<SimDrawCard>()) { new("probe") };
        if (type == typeof(IReadOnlyList<(string Monster, double Chance)>))
            return new List<(string, double)>((IReadOnlyList<(string Monster, double Chance)>?)original ?? Array.Empty<(string, double)>()) { ("Probebot", 0.5) };
        if (type == typeof(IReadOnlyList<SimCardType>)) return new List<SimCardType>((IReadOnlyList<SimCardType>?)original ?? Array.Empty<SimCardType>()) { SimCardType.Curse };
        if (type == typeof(IReadOnlyList<SimCard>)) return new List<SimCard>((IReadOnlyList<SimCard>?)original ?? Array.Empty<SimCard>()) { new("", SimCardType.Curse) { Affliction = SimAffliction.Hexed } };
        if (type == typeof(IReadOnlyList<SimFollowedCopy>))
            return new List<SimFollowedCopy>((IReadOnlyList<SimFollowedCopy>?)original ?? Array.Empty<SimFollowedCopy>()) { new(new SimDrawCard("probe") { Listens = "probe" }, SimCopyPile.Play) };
        if (type == typeof(IReadOnlyList<SimDrawGroup>)) return new List<SimDrawGroup>((IReadOnlyList<SimDrawGroup>?)original ?? Array.Empty<SimDrawGroup>()) { new(new SimDrawCard("probe"), Count: -1) };
        if (type == typeof(AttackResult)) return new AttackResult(Hit: 0, Receiver: 0, Unblocked: 4, (AttackResult?)original);
        if (type == typeof(MovePlace)) return new MovePlace(System.Collections.Immutable.ImmutableArray.Create(((MovePlace?)original)?.Path.Length ?? 0), NextHit: 1, AskedAtStart: null, Landed: 0, HitsLanded: 0);
        if (type == typeof(SimStunnedMove)) return new SimStunnedMove(((SimStunnedMove?)original)?.Name + "x", (state, _) => new[] { state });
        if (type == typeof(List<SimEnemy>) || type == typeof(List<SimPlayer>) || type == typeof(SimPlayer)) return null; // their fields are checked one by one
        return null;
    }

    /// <summary>Every field of the state and of what it holds, as (name, the object holding it in a copy, the field).</summary>
    private static IEnumerable<(string Name, Func<SimState, object> Holder, Member Field)> AllFields()
    {
        foreach (var field in MembersOf(typeof(SimState))) yield return ($"SimState.{field.Name}", branch => branch, field);
        foreach (var field in MembersOf(typeof(SimPlayer))) yield return ($"SimPlayer.{field.Name}", branch => branch.You, field);
        foreach (var field in MembersOf(typeof(SimPlayer))) yield return ($"SimPlayer.{field.Name} (teammate)", branch => branch.MutableTeammate(teammateIndex: 0), field);
        foreach (var field in MembersOf(typeof(SimEnemy))) yield return ($"SimEnemy.{field.Name}", branch => branch.MutableEnemyAt(index: 0), field);
        foreach (var field in MembersOf(typeof(SimOrb))) yield return ($"SimOrb.{field.Name}", branch => branch.You.OwnOrbs()[0], field);
        // The card play in progress (decision #527): SimState's own, made or copied for the branch by its PlayToChange.
        var play = typeof(SimState).GetNestedType("PlayInProgress", BindingFlags.NonPublic)!;
        var toChange = typeof(SimState).GetMethod("PlayToChange", BindingFlags.Instance | BindingFlags.NonPublic)!;
        foreach (var field in MembersOf(play)) yield return ($"PlayInProgress.{field.Name}", branch => toChange.Invoke(branch, null)!, field);
        // The board's own facts (decision #767): SimState's own, copied for the branch by its BoardToChange.
        var board = typeof(SimState).GetNestedType("BoardFacts", BindingFlags.NonPublic)!;
        var boardToChange = typeof(SimState).GetMethod("BoardToChange", BindingFlags.Instance | BindingFlags.NonPublic)!;
        foreach (var field in MembersOf(board)) yield return ($"BoardFacts.{field.Name}", branch => boardToChange.Invoke(branch, null)!, field);
    }

    /// <summary>A copy's change to the play in progress it shares reaches neither the state it was copied from nor a frame put aside (decision #527).</summary>
    [Fact]
    public void APlayInProgressIsCopiedBeforeABranchChangesIt()
    {
        var start = Board();
        start.PlayTaken = 2;
        var copy = start.Clone();
        copy.PlayTaken = 3;
        Assert.Equal(2, start.PlayTaken);
        var frame = copy.SaveFrame();
        copy.PlayTaken = 4;
        copy.RestoreFrame(frame);
        Assert.Equal(3, copy.PlayTaken);
        var again = copy.Clone();
        again.PlayTaken = 5;
        Assert.Equal(3, copy.PlayTaken);
    }

    /// <summary>
    /// A copy's change to the board's facts it shares (the turn's start counting the turn on, a creature joining forgetting the slots) reaches neither
    /// the state it was copied from nor another copy of it (decision #767); copies that change nothing share one.
    /// </summary>
    [Fact]
    public void TheBoardsFactsAreCopiedBeforeABranchChangesThem()
    {
        var start = Board();
        start.TurnNumber = 2;
        start.EncounterSlots = 4;
        var copy = start.Clone();
        var sibling = start.Clone();
        copy.TurnNumber++;
        copy.EncounterSlots = null;
        Assert.Equal((2, 4), (start.TurnNumber, start.EncounterSlots));
        Assert.Equal((2, 4), (sibling.TurnNumber, sibling.EncounterSlots));
        Assert.Equal((3, (int?)null), (copy.TurnNumber, copy.EncounterSlots));
        var again = copy.Clone();
        again.RoundNumber = 9;
        Assert.NotEqual(9, copy.RoundNumber);
        Assert.Same(start.Vars, sibling.Vars);
    }

    /// <summary>A card play's end lets its context go, but where a card played from a pile goes and the hand's changes a play around it keeps.</summary>
    [Fact]
    public void ACardPlaysEndKeepsOnlyWhatOutlastsIt()
    {
        var state = Board();
        state.CurrentPlay = new SimCardPlay(new SimCard("Played", SimCardType.Skill), Who.You, Who.None, PlayIndex: 0, PlayCount: 1, AutoPlay: false) { Serial = 2 };
        state.PlayTaken = 1;
        state.PlayResultLocation = SimResultLocation.Exhaust;
        state.EndCardPlay(fromPile: false);
        Assert.Null(state.CurrentPlay);
        Assert.Equal(0, state.PlayTaken);
        Assert.Equal(SimResultLocation.Default, state.PlayResultLocation);

        state.CurrentPlay = new SimCardPlay(new SimCard("Inner", SimCardType.Skill), Who.You, Who.None, PlayIndex: 0, PlayCount: 1, AutoPlay: true) { Serial = 3 };
        state.PlayResultLocation = SimResultLocation.Exhaust;
        (state.PlayHandChanges, state.PlayHandChangesBy) = (new[] { new SimDrawGroup(new SimDrawCard("kept"), Count: 1) }, 2);
        state.EndCardPlay(fromPile: true);
        Assert.Null(state.CurrentPlay);
        Assert.Equal(SimResultLocation.Exhaust, state.PlayResultLocation);
        Assert.Equal(2, state.PlayHandChangesBy);
        Assert.Single(state.PlayHandChanges!);

        state.CurrentPlay = new SimCardPlay(new SimCard("Keeper", SimCardType.Skill), Who.You, Who.None, PlayIndex: 0, PlayCount: 1, AutoPlay: false) { Serial = 2 };
        state.EndCardPlay(fromPile: false);
        Assert.Null(state.PlayHandChanges);
        Assert.Equal(0, state.PlayHandChangesBy);
    }

    [Fact]
    public void EveryFieldIsInTheBranchKeyOrSaysWhyNot()
    {
        var start = Board();
        var key = start.Key();
        var missing = new List<string>();
        var unknown = new List<string>();
        var listedUsed = new HashSet<string>();
        foreach (var (name, holder, field) in AllFields())
        {
            var plain = name.Replace(" (teammate)", "");
            if (NotKeyed.ContainsKey(plain)) { listedUsed.Add(plain); continue; }
            var copy = start.Clone();
            var obj = holder(copy);
            var changed = Changed(field.Get(obj), field.Type);
            if (changed == null)
            {
                if (field.Type is { } type && (type == typeof(List<SimEnemy>) || type == typeof(List<SimPlayer>) || type == typeof(SimPlayer))) continue;
                unknown.Add($"{name} ({field.Type.Name})");
                continue;
            }
            field.Set(obj, changed);
            if (copy.Key() == key) missing.Add(name);
        }
        var stale = NotKeyed.Keys.Where(otherKey => !listedUsed.Contains(otherKey)).ToList();
        Assert.True(unknown.Count == 0, "Fields this test can't change (teach Changed their type): " + string.Join(", ", unknown));
        Assert.True(stale.Count == 0, "Listed fields that no longer exist: " + string.Join(", ", stale));
        Assert.True(missing.Count == 0, "Fields the branch key leaves out (add them to SimState.Key, or to NotKeyed with why): " + string.Join(", ", missing));
    }
}
