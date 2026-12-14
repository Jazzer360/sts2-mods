using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.MonsterMoves.MonsterMoveStateMachine;

namespace SpireQoL.Sim;

/// <summary>
/// The powers an enemy's move applies (decision #72: what a player who knows the game knows about a move), read from the move's
/// own code: its perform method (MoveState._onPerform; an async method, so its state machine's MoveNext) calls
/// PowerCmd.Apply&lt;T&gt; for each power. The amount is the value passed in when it's a constant or a number the monster keeps
/// (a property like CorpseSlug.GoopFrailAmt, read now: ascension included); otherwise unknown (null). Not the target: a debuff
/// intent's power lands on you, a buff's on the enemy side, as the intent already says.
/// </summary>
internal static class MovePowers
{
    /// <summary>
    /// A power the move applies and its amount (null: unknown). <paramref name="Maybe"/>: it lands only on some of the move's branches,
    /// and nothing here can tell which (no MoveBranches rule, or a later move whose deciding state can still change): shown without a
    /// number, and the forecast check doesn't hold the move to it.
    /// </summary>
    public sealed record Applied(Type Power, decimal? Amount, bool Maybe = false);

    /// <summary>
    /// Per perform method: each Apply call's power, how its amount is read (a constant or a getter), or nothing; and whether it runs
    /// on every way through the move (<paramref name="Certain"/>) or only on some branches (decision #109). <paramref name="OnItsOwnCreature"/>: its
    /// target is the move's own monster (base.Creature, pushed just before the amount: the Ceremonial Beast's Stamp gives itself Plow, a debuff).
    /// </summary>
    internal sealed record Call(Type Power, decimal? Constant, MethodInfo? Getter, bool Certain = true, bool Negated = false, Arithmetic? Combined = null,
        bool OnItsOwnCreature = false);

    /// <summary>
    /// The amount is its first number combined with another the monster keeps (Axebot's Boot Up: BootUpStrGain * RespawnCount): the
    /// operation and the getter of the second.
    /// </summary>
    internal sealed record Arithmetic(OpCode Operator, MethodInfo Right);

    /// <summary>A read amount: the first number (constant or getter), combined with another when combined is set.</summary>
    private static decimal? Evaluate(MonsterModel monster, decimal? constant, MethodInfo? getter, Arithmetic? combined)
    {
        decimal? Get(MethodInfo method)
        {
            if (!method.DeclaringType!.IsInstanceOfType(monster)) return null;
            try { return Convert.ToDecimal(method.Invoke(monster, null)); } catch { return null; }
        }
        var amount = getter != null ? Get(getter) : constant;
        if (combined == null || amount is not { } left) return amount;
        if (Get(combined.Right) is not { } right) return null;
        if (combined.Operator == OpCodes.Mul) return left * right;
        if (combined.Operator == OpCodes.Add) return left + right;
        if (combined.Operator == OpCodes.Sub) return left - right;
        return right != 0 && combined.Operator == OpCodes.Div ? Math.Truncate(left / right) : null;
    }

    private static bool IsArithmetic(CodeInstruction ins) => ins.opcode == OpCodes.Mul || ins.opcode == OpCodes.Add || ins.opcode == OpCodes.Sub || ins.opcode == OpCodes.Div;

    private static readonly Dictionary<MethodInfo, List<Call>> Calls = new();

    /// <summary>
    /// The powers a move applies, in the order its code applies them (empty when none or unreadable). Powers on only some of the move's
    /// branches (decision #109) are settled by the move's rule (MoveBranches) when <paramref name="now"/> (the move about to happen:
    /// the state that decides it is the state now); for a later move, only where every test on the way to them holds whenever the move is made
    /// (decision #841: MoveBranches.FromCode's later reading, Fabricator's live fight and its own life); otherwise, or with no rule, they're Maybe. <paramref name="before"/>: for a later move (Intent
    /// Forecast), the moves its monster makes before it (the one on screen first); an amount read from a number of the monster's own that one of them
    /// changes (Aeonglass's AdditionalStrength, one more after each Increasing Intensity) isn't the number read now: shown without one (decision #511).
    /// <paramref name="creaturesAdded"/>: for a later move, the creatures the projection has it add in its turn (decision #846: ProjectedHits.CreaturesAdded,
    /// which settles a power on the creature it adds, Ovicopter's Minion on its eggs); null where not known.
    /// </summary>
    public static List<Applied> Of(MonsterModel monster, MoveState move, bool now = true, IReadOnlyList<MoveState>? before = null, int? creaturesAdded = null)
    {
        var result = new List<Applied>();
        try
        {
            if (Sts2Mods.Core.Game.Sts2State.Private(move, Sts2Mods.Core.Game.ReflectedMembers.OnPerform, fallback: null) is not { } perform) return result;
            List<Call> calls;
            lock (Calls)
            {
                if (!Calls.TryGetValue(perform.Method, out calls!)) Calls[perform.Method] = calls = Read(perform.Method);
            }
            var changed = !now && before is { Count: > 0 } ? ChangedBy(before) : null;
            foreach (var call in calls)
            {
                var amount = Evaluate(monster, call.Constant, call.Getter, call.Combined);
                if (changed is { Count: > 0 } && (Reads(call.Getter, changed) || Reads(call.Combined?.Right, changed))) amount = null;
                if (call.Negated && amount is { } positive) amount = -positive; // -SpikenAmount: Toadpole's Spike Spit takes its Thorns away
                if (amount is { } given) amount = ScaledForPlayers(monster, call.Power, given, call.OnItsOwnCreature);
                result.Add(new Applied(call.Power, amount, Maybe: !call.Certain));
            }
            if (result.Any(applied => applied.Maybe))
            {
                var settled = now ? MoveBranches.Settle(monster, perform.Method, result) : MoveBranches.FromCode(monster, perform.Method, result, later: true, creaturesAdded);
                result = settled?.ToList() ?? Maybes(result);
            }
        }
        catch
        {
            // unreadable: no powers shown
        }
        return result;
    }

    /// <summary>
    /// A power a move gives the enemy side as PowerCmd.Apply lands it in a fight of more than one player: the power's own GetScaledAmountForMultiplayer
    /// when its ShouldScaleInMultiplayer is true (the game's code, called on its canonical model), else as the move gives it. PowerCmd.Apply scales one
    /// landing on an enemy whatever its type: a buff (it lands on the enemy side, as its intent says), and a debuff the move gives its own monster
    /// (<paramref name="onItsOwnCreature"/>, decision #834: the Ceremonial Beast's Plow showed 150 in a two-player fight and landed 330). A dev review: Thieving
    /// Hopper's Flutter showed 5 in a two-player fight and landed 12. Any other debuff lands on a player, which PowerCmd.Apply never scales: no move on
    /// either branch gives one to another enemy (decision #837: MovePowerScalingTests.EveryDebuffAMoveGivesAnotherCreatureIsKnown, which fails on one).
    /// </summary>
    private static decimal ScaledForPlayers(MonsterModel monster, Type power, decimal amount, bool onItsOwnCreature)
    {
        try
        {
            // A canonical monster (the moves read outside a fight) has no creature: as the move gives it.
            if (monster.IsCanonical || monster.Creature is not { CombatState: { } combat } creature || combat.Players.Count <= 1) return amount;
            var canonical = ModelDb.GetById<PowerModel>(ModelDb.GetId(power));
            if (!canonical.ShouldScaleInMultiplayer || canonical.Type != MegaCrit.Sts2.Core.Entities.Powers.PowerType.Buff && !onItsOwnCreature) return amount;
            return canonical.GetScaledAmountForMultiplayer(combat, creature, amount, creature, cardSource: null);
        }
        catch
        {
            return amount; // its scaling couldn't be asked: the move's own amount, as before
        }
    }

    /// <summary>
    /// The monster's own fields <paramref name="moves"/>' code writes (decision #511): each move's perform (its async state machine's MoveNext), and the
    /// monster's own methods it calls (a setter: Aeonglass's set_AdditionalStrength), a few calls deep.
    /// </summary>
    private static HashSet<FieldInfo> ChangedBy(IReadOnlyList<MoveState> moves)
    {
        var fields = new HashSet<FieldInfo>();
        foreach (var move in moves)
            if (Sts2Mods.Core.Game.Sts2State.Private(move, Sts2Mods.Core.Game.ReflectedMembers.OnPerform, fallback: null) is { } perform)
                fields.UnionWith(OwnFields(perform.Method, written: true));
        return fields;
    }

    /// <summary>A monster's getter reads one of <paramref name="fields"/>, itself or through the monster's own methods it calls (decision #511).</summary>
    private static bool Reads(MethodInfo? getter, HashSet<FieldInfo> fields) => getter != null && OwnFields(getter, written: false).Overlaps(fields);

    /// <summary>
    /// The fields of its monster's own classes (a MonsterModel's) a method reads or writes, itself and the monster's own methods it calls, followed by the
    /// walk the powers' reading shares (MonsterCode.OwnCalls: three calls deep, an async method's state machine read for its body), a method made
    /// into a delegate followed too (it may run as the move does). Read once a method; code that can't be read touches none.
    /// </summary>
    private static IReadOnlySet<FieldInfo> OwnFields(MethodInfo method, bool written)
    {
        lock (FieldUses)
        {
            if (FieldUses.TryGetValue((method, written), out var known)) return known;
        }
        var found = new HashSet<FieldInfo>();
        IReadOnlyList<CodeInstruction>? Readable(MethodBase body)
        {
            try { return CodeOf(body); }
            catch (Exception exception) when (exception is InvalidOperationException or NotSupportedException or ArgumentException) { return null; }
        }
        foreach (var reached in Procs.Programs.MonsterCode.OwnCalls(method, body => Readable(body) is { } code ? CallsIn(code, delegates: true) : []).All())
            foreach (var instruction in Readable(reached.Body) ?? [])
                if (instruction.operand is FieldInfo { IsStatic: false } field && typeof(MonsterModel).IsAssignableFrom(field.DeclaringType)
                    && (written ? instruction.opcode == OpCodes.Stfld : instruction.opcode == OpCodes.Ldfld || instruction.opcode == OpCodes.Ldflda))
                    found.Add(field);
        lock (FieldUses) FieldUses[(method, written)] = found;
        return found;
    }

    private static readonly Dictionary<(MethodInfo Method, bool Written), IReadOnlySet<FieldInfo>> FieldUses = new();

    /// <summary>One CreatureCmd.GainBlock call of a move on its own enemy (base.Creature): its amount, as for powers, and its props.</summary>
    internal sealed record BlockCall(decimal? Constant, MethodInfo? Getter, int Props, Arithmetic? Combined = null);

    private static readonly Dictionary<MethodInfo, List<BlockCall>> BlockCalls = new();

    /// <summary>
    /// The block a move gives its own enemy (CreatureCmd.GainBlock on base.Creature: block it gives others, Guardbot's, isn't
    /// counted), through the game's block math as things stand (Hook.ModifyBlock: Frail, Dexterity), summed over its calls.
    /// Null when the move gives it none, or when an amount isn't a number we can read (then no number is shown).
    /// <paramref name="now"/> false (a later move, Intent Forecast): the move's own amounts, summed (decision #399), and null where the block math
    /// wouldn't leave them as they are: it changes them now, or the enemy's moves give Dexterity; or where one of <paramref name="before"/> (its moves
    /// before it) changes a number of its own an amount reads (decision #511).
    /// </summary>
    public static int? BlockOf(MonsterModel monster, MoveState move, bool now = true, IReadOnlyList<MoveState>? before = null)
    {
        try
        {
            if (Sts2Mods.Core.Game.Sts2State.Private(move, Sts2Mods.Core.Game.ReflectedMembers.OnPerform, fallback: null) is not { } perform) return null;
            List<BlockCall> calls;
            lock (BlockCalls)
            {
                if (!BlockCalls.TryGetValue(perform.Method, out calls!)) BlockCalls[perform.Method] = calls = ReadBlock(perform.Method);
            }
            if (calls.Count == 0) return null;
            // A later move: no number for an enemy whose moves give Dexterity, which its block math adds (The Forgotten's Miasma steals yours, each one
            // blocking for more): its block then isn't the move's own amount, and the forecast doesn't follow it (decision #399).
            if (!now && GivesDexterity(monster.GetType())) return null;
            var changed = !now && before is { Count: > 0 } ? ChangedBy(before) : null;
            var creature = monster.Creature;
            var (total, modified) = (0m, 0m);
            foreach (var blockCall in calls)
            {
                var amount = Evaluate(monster, blockCall.Constant, blockCall.Getter, blockCall.Combined);
                if (amount is not { } known || changed is { Count: > 0 } && (Reads(blockCall.Getter, changed) || Reads(blockCall.Combined?.Right, changed))) return null;
                total += known;
                modified += creature.CombatState is { } combat
                    ? MegaCrit.Sts2.Core.Hooks.Hook.ModifyBlock(combat, creature, known, (MegaCrit.Sts2.Core.ValueProps.ValueProp)blockCall.Props, null, null, out _)
                    : known;
            }
            // Its block math changes it now (Dexterity or Frail on it): a later move's block isn't its own amount either.
            if (!now) return modified == total ? (int)total : null;
            return (int)modified;
        }
        catch
        {
            return null;
        }
    }

    private static readonly Dictionary<Type, bool> DexterityGivers = new();

    /// <summary>Whether one of the monster class's moves applies Dexterity (to anyone), from the moves' code (read at load, as Of reads it).</summary>
    private static bool GivesDexterity(Type monster)
    {
        lock (DexterityGivers)
        {
            if (DexterityGivers.TryGetValue(monster, out var known)) return known;
        }
        var gives = false;
        foreach (var perform in Procs.Programs.MonsterCode.Moves(monster))
        {
            List<Call> calls;
            lock (Calls)
            {
                if (!Calls.TryGetValue(perform, out calls!)) Calls[perform] = calls = Read(perform);
            }
            gives |= calls.Any(call => call.Power == typeof(MegaCrit.Sts2.Core.Models.Powers.DexterityPower));
        }
        lock (DexterityGivers) DexterityGivers[monster] = gives;
        return gives;
    }

    /// <summary>
    /// Reads every move of each monster class (its powers and its block, as Of and BlockOf ask) into their caches, once a launch on the load's
    /// worker (decision #254): Intent Details and the intents' corners otherwise read them on the game's thread on a fight's first frame. Each
    /// read is made outside the lock the frame takes, so the frame never waits on one. Code only, never a monster.
    /// </summary>
    /// <returns>How many moves were read.</returns>
    internal static int ReadAtLoad(IEnumerable<Type> monsters)
    {
        var read = 0;
        foreach (var monster in monsters)
            foreach (var perform in Procs.Programs.MonsterCode.Moves(monster))
            {
                try
                {
                    bool have;
                    List<Call>? calls;
                    lock (Calls) have = Calls.TryGetValue(perform, out calls);
                    if (!have)
                    {
                        calls = Read(perform);
                        lock (Calls) Calls.TryAdd(perform, calls);
                    }
                    // What it changes of its monster, and what its amounts read (decision #511: Intent Forecast's later moves).
                    OwnFields(perform, written: true);
                    foreach (var call in calls!)
                    {
                        if (call.Getter != null) OwnFields(call.Getter, written: false);
                        if (call.Combined?.Right is { } right) OwnFields(right, written: false);
                    }
                    lock (BlockCalls) have = BlockCalls.ContainsKey(perform);
                    if (!have)
                    {
                        var block = ReadBlock(perform);
                        lock (BlockCalls) BlockCalls.TryAdd(perform, block);
                    }
                    read++;
                }
                catch
                {
                    // read on the fight's ask instead, as before
                }
            }
        return read;
    }

    /// <summary>
    /// The block calls of a move (CreatureCmd.GainBlock on its own creature), in the order its code makes them: its own, and those of the monster's own
    /// methods it calls (decision #843), followed by the walk its powers are read with (MonsterCode.OwnCalls), each called method's in the place of its call.
    /// </summary>
    internal static List<BlockCall> ReadBlock(MethodInfo method)
    {
        return ReadReachedBlock(Procs.Programs.MonsterCode.OwnCalls(method, body => CallsIn(CodeOf(body))));
    }

    /// <summary>The block calls in a reached method's body, with those of the methods it calls in their place (ReadBlock).</summary>
    private static List<BlockCall> ReadReachedBlock(Procs.Programs.MonsterCode.OwnCall reached)
    {
        var code = CodeOf(reached.Body);
        var called = reached.Calls.ToLookup(call => call.At, call => call.Called);
        var calls = new List<BlockCall>();
        var move = (int)MegaCrit.Sts2.Core.ValueProps.ValueProp.Move;
        for (var i = 0; i < code.Count; i++)
        {
            if (called.Contains(i))
            {
                foreach (var each in called[i]) calls.AddRange(ReadReachedBlock(each));
                continue;
            }
            if (code[i].operand is not MethodInfo { Name: "GainBlock" } otherMethod || otherMethod.DeclaringType?.Name != "CreatureCmd") continue;
            var parameterInfos = otherMethod.GetParameters();
            if (parameterInfos.Length < 2 || parameterInfos[1].ParameterType != typeof(decimal))
            {
                // A BlockVar or another shape: the amount can't be read.
                if (OnOwnCreature(code, i - 1, span: 8)) calls.Add(new BlockCall(Constant: null, Getter: null, move));
                continue;
            }
            if (AmountBefore(code, i) is not var (constant, getter, at, combined))
            {
                if (OnOwnCreature(code, i - 1, span: 8)) calls.Add(new BlockCall(Constant: null, Getter: null, move));
                continue;
            }
            // The creature is pushed just before the amount: base.Creature (MonsterModel.get_Creature) means its own.
            if (!OnOwnCreature(code, at - 1, span: 3)) continue;
            // The props follow the amount (after its conversion to decimal for a constant).
            var after = getter != null ? at + 1 : at + 2;
            var props = after < code.Count && Constant(code[after]) is { } otherConstant ? (int)otherConstant : move;
            calls.Add(new BlockCall(constant, getter, props, combined));
        }
        return calls;
    }

    /// <summary>
    /// PowerCmd.Apply's target, pushed just before its amount (at <paramref name="amountAt"/>), is the move's own monster (base.Creature): a
    /// MonsterModel.get_Creature call right before the amount, or right before the load of the monster an amount read from a getter of its own
    /// (<paramref name="fromGetter"/>) starts with. A target pushed any other way (the move's targets, a creature looked up) isn't.
    /// </summary>
    private static bool TargetIsItsOwnCreature(IReadOnlyList<CodeInstruction> code, int amountAt, bool fromGetter)
    {
        var at = amountAt - 1;
        // The monster the getter is called on: a local or an argument, or the state machine's field holding it (ldarg.0, ldfld <>4__this).
        if (fromGetter)
            while (at >= 0 && amountAt - at <= 2 && (code[at].IsLdloc() || code[at].IsLdarg() || code[at].opcode == OpCodes.Ldfld)) at--;
        return at >= 0 && code[at].operand is MethodInfo { Name: "get_Creature" } method && typeof(MonsterModel).IsAssignableFrom(method.DeclaringType);
    }

    /// <summary>A MonsterModel.get_Creature call within <paramref name="span"/> instructions back from <paramref name="from"/>.</summary>
    private static bool OnOwnCreature(IReadOnlyList<CodeInstruction> code, int from, int span)
    {
        for (var j = from; j >= Math.Max(0, from - span + 1); j--)
            if (code[j].operand is MethodInfo { Name: "get_Creature" } method && typeof(MonsterModel).IsAssignableFrom(method.DeclaringType)) return true;
        return false;
    }

    /// <summary>
    /// Branch powers no rule settles: each power once, a power that also lands on every branch shown as certain, the rest Maybe with
    /// no number (two branches giving different amounts: neither is promised).
    /// </summary>
    private static List<Applied> Maybes(List<Applied> all)
    {
        var shown = new List<Applied>();
        foreach (var applied in all)
        {
            if (shown.Any(otherApplied => otherApplied.Power == applied.Power)) continue;
            var same = all.Where(otherApplied => otherApplied.Power == applied.Power).ToList();
            shown.Add(same.Any(otherApplied => !otherApplied.Maybe) && same.All(otherApplied => otherApplied.Amount == same[0].Amount) ? same.First(otherApplied => !otherApplied.Maybe) : new Applied(applied.Power, Amount: null, Maybe: true));
        }
        return shown;
    }

    /// <summary>The move's Apply calls as read from its code (the catalog scan and the rules' shape checks).</summary>
    internal static List<Call> CallsOf(MethodInfo method) => Read(method);

    /// <summary>
    /// The move's Apply calls in the order its code makes them: its own, and those of the monster's own methods it calls (decision #838: Fabricator's
    /// SpawnBot gives each bot Minion), followed by the walk the catalog's scan shares (MonsterCode.OwnCalls), each called method's in the place of its call.
    /// </summary>
    private static List<Call> Read(MethodInfo method)
    {
        var walk = Procs.Programs.MonsterCode.OwnCalls(method, body => CallsIn(CodeOf(body)));
        var calls = ReadReached(walk, out var made);
        // Made but applied another way (Dampen: added to the target directly): the icon alone.
        if (calls.Count == 0 && made != null) calls.Add(new Call(made, Constant: null, Getter: null));
        return calls;
    }

    /// <summary>A body's instructions, read once a launch and shared by every reading (GameCode.Kept: the walk lists a body's calls, then its reading reads it).</summary>
    private static IReadOnlyList<CodeInstruction> CodeOf(MethodBase body) => Diagnostics.GameCode.Kept(body);

    /// <summary>
    /// The calls in a body's code (call and callvirt), by index, with the method each names: what MonsterCode.OwnCalls follows. <paramref name="delegates"/>:
    /// a method made into a delegate too (ldftn: a lambda, a method group passed on), which may run then, later or never.
    /// </summary>
    private static IEnumerable<(int At, MethodBase? Callee)> CallsIn(IReadOnlyList<CodeInstruction> code, bool delegates = false)
    {
        for (var i = 0; i < code.Count; i++)
            if ((code[i].opcode == OpCodes.Call || code[i].opcode == OpCodes.Callvirt || delegates && (code[i].opcode == OpCodes.Ldftn || code[i].opcode == OpCodes.Ldvirtftn))
                && code[i].operand is MethodBase callee)
                yield return (i, callee);
    }

    /// <summary>
    /// The Apply calls in a reached method's body, with those of the methods it calls in its place (in the order the code runs them). Each is certain
    /// only where it's on every way through its own method and each call on the way to it is on every way through its caller (decision #109).
    /// <paramref name="made"/>: the power the body itself made last (ModelDb.Power&lt;T&gt;()), for the move's own made-not-applied power.
    /// </summary>
    private static List<Call> ReadReached(Procs.Programs.MonsterCode.OwnCall reached, out Type? made)
    {
        var code = CodeOf(reached.Body);
        var called = reached.Calls.ToLookup(call => call.At, call => call.Called);
        var found = new List<List<Call>>();
        var at = new List<int>();
        made = null; // a power made first (ModelDb.Power<T>().ToMutable(): Sandpit, Dampen), applied by the plain Apply
        for (var i = 0; i < code.Count; i++)
        {
            if (called.Contains(i))
            {
                foreach (var each in called[i])
                {
                    var inner = ReadReached(each, out _);
                    if (inner.Count == 0) continue;
                    found.Add(inner);
                    at.Add(i);
                }
                continue;
            }
            if (code[i].operand is not MethodInfo otherMethod) continue;
            if (otherMethod is { IsGenericMethod: true, Name: "Power" } && otherMethod.DeclaringType?.Name == "ModelDb")
            {
                made = otherMethod.GetGenericArguments()[0];
                continue;
            }
            if (otherMethod.Name != "Apply" || otherMethod.DeclaringType?.Name != "PowerCmd") continue;
            var power = otherMethod.IsGenericMethod ? otherMethod.GetGenericArguments()[0] : made;
            if (power == null) continue;
            // A getter followed by a neg: the amount is minus that number (Toadpole's Spike Spit applies -SpikenAmount Thorns).
            found.Add(new List<Call>
            {
                AmountBefore(code, i) is var (constant, getter, from, combined)
                    ? new Call(power, constant, getter, Negated: getter != null && combined == null && from + 1 < code.Count && code[from + 1].opcode == OpCodes.Neg, Combined: combined,
                        OnItsOwnCreature: TargetIsItsOwnCreature(code, from, getter != null))
                    : new Call(power, Constant: null, Getter: null),
            });
            at.Add(i);
        }
        if (found.Count == 0) return new List<Call>();
        var certain = Branches.OnEveryPath(code, at);
        var calls = new List<Call>();
        for (var index = 0; index < found.Count; index++)
            calls.AddRange(found[index].Select(call => call with { Certain = call.Certain && certain[index] }));
        return calls;
    }

    /// <summary>
    /// The amount argument: looking back from the call, the first number the monster keeps (an instance getter with a numeric
    /// result) or a constant made into a decimal. Its applier (base.Creature) and card (null) come after it, so they're passed over.
    /// A getter that's the second number of an operation (A * B: the operation follows it) makes the amount that operation, read when
    /// its first number is another getter or a constant; any other computed amount isn't a number we can read (null).
    /// </summary>
    private static (decimal?, MethodInfo?, int, Arithmetic?)? AmountBefore(IReadOnlyList<CodeInstruction> code, int call)
    {
        static bool IsGetter(CodeInstruction ins, out MethodInfo getter)
        {
            getter = (ins.operand as MethodInfo)!;
            return ins.operand is MethodInfo { IsStatic: false } method && method.Name.StartsWith("get_", StringComparison.Ordinal) && method.GetParameters().Length == 0
                   && Numeric(method.ReturnType) && typeof(MonsterModel).IsAssignableFrom(method.DeclaringType);
        }
        for (var j = call - 1; j >= Math.Max(0, call - 12); j--)
        {
            var ins = code[j];
            if (IsGetter(ins, out var method))
            {
                if (j + 1 >= call || !IsArithmetic(code[j + 1])) return (null, method, j, null);
                // The second number of an operation: its first is just before its own push of the monster (ldarg.0, call).
                var combined = new Arithmetic(code[j + 1].opcode, method);
                if (j >= 3 && IsGetter(code[j - 2], out var left)) return (null, left, j - 2, combined);
                if (j >= 2 && Constant(code[j - 2]) is { } leftConstant) return (leftConstant, null, j - 2, combined);
                return null;
            }
            if (Constant(ins) is { } constant && j + 1 < code.Count && ToDecimal(code[j + 1])) return (constant, null, j, null);
            // 1m, 0m, -1m compile to decimal's static fields.
            if (ins.operand is FieldInfo { IsStatic: true } field && field.DeclaringType == typeof(decimal))
                return field.Name switch { "One" => (1m, null, j, null), "Zero" => (0m, null, j, null), "MinusOne" => (-1m, null, j, null), _ => null };
            // Another call that makes a value (a Dynamic var, a calculation): not a number we can read.
            if (ins.operand is MethodInfo other && Numeric(other.ReturnType) && other.Name != "op_Implicit") return null;
        }
        return null;
    }

    private static bool Numeric(Type type) => type == typeof(int) || type == typeof(decimal) || type == typeof(float) || type == typeof(double);

    private static bool ToDecimal(CodeInstruction next) =>
        (next.operand is MethodInfo { Name: "op_Implicit" } method && method.ReturnType == typeof(decimal))
        || (next.opcode == OpCodes.Newobj && next.operand is ConstructorInfo constructorInfo && constructorInfo.DeclaringType == typeof(decimal));

    private static decimal? Constant(CodeInstruction ins)
    {
        var opCode = ins.opcode;
        if (opCode == OpCodes.Ldc_I4_M1) return -1;
        if (opCode == OpCodes.Ldc_I4_0) return 0;
        if (opCode == OpCodes.Ldc_I4_1) return 1;
        if (opCode == OpCodes.Ldc_I4_2) return 2;
        if (opCode == OpCodes.Ldc_I4_3) return 3;
        if (opCode == OpCodes.Ldc_I4_4) return 4;
        if (opCode == OpCodes.Ldc_I4_5) return 5;
        if (opCode == OpCodes.Ldc_I4_6) return 6;
        if (opCode == OpCodes.Ldc_I4_7) return 7;
        if (opCode == OpCodes.Ldc_I4_8) return 8;
        if (opCode == OpCodes.Ldc_I4 || opCode == OpCodes.Ldc_I4_S) return Convert.ToDecimal(ins.operand);
        if (opCode == OpCodes.Ldc_R4 || opCode == OpCodes.Ldc_R8) return Convert.ToDecimal(ins.operand);
        return null;
    }
}
