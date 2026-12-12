using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Cards;
using SpireQoL.Procs.Programs;
using Sts2Mods.Core.Game;

namespace SpireQoL.Sim;

/// <summary>
/// A card's own energy (decision #117): every PlayerCmd.GainEnergy its code makes, read from its compiled code. A gain in its OnPlay is a
/// step of its program, translated with the rest of the play (decision #193: SimAdapter.EnergyFrom, its amount, its player and its condition
/// its own); a gain in a hook of the card's own is a step of its class read from its code where the engine runs that hook for a card (decision #529:
/// Epic Retrieval's AfterArrowDislodged), <see cref="Rules"/> covers one the engine follows by a rule of its own, and <see cref="Reviewed"/> says why a
/// gain isn't simulated. The
/// catalog scan (CardEnergyTests) holds every card in the installed game that gains energy outside its OnPlay to one of the two, so a new card
/// can't gain energy the simulator doesn't count (the Pael's Tears tab and the energy check after each play depend on it).
/// </summary>
internal static class CardEnergy
{
    /// <summary>One GainEnergy call in a card's code: the method it's in, whether every way through that method passes it.</summary>
    internal sealed record Call(string Method, bool Certain, bool ToOwner, bool FromEnergyVar);

    /// <summary>
    /// Cards that gain energy outside their OnPlay (a hook of their own), with what gives it. A gain in OnPlay is a step of the card's program,
    /// translated for every card (SimAdapter.EnergyFrom: its amount and its player its arguments), so it needs nothing here.
    /// </summary>
    internal static readonly Dictionary<string, string> Rules = new()
    {
        [nameof(DrumOfBattle)] = "when it's exhausted (its own AfterCardExhausted, WhenExhausted), as many times as its hook's shape read from its code says (ExhaustTimesOf, decision #536): from your hand by another play (ExhaustFromHandAction), or its own exhaust (Corruption)",
    };

    /// <summary>Cards that gain energy the simulator doesn't count, and why.</summary>
    internal static readonly Dictionary<string, string> Reviewed = new();

    /// <summary>
    /// The energy a card gives when it's exhausted: a gain of its Energy value to its owner in its own AfterCardExhausted (Drum of
    /// Battle), read from its code; 0 for any other card. It's what SimPlayer.ExhaustingInHand holds.
    /// </summary>
    internal static int WhenExhausted(CardModel card) =>
        CallsOf(card.GetType()).Any(call => call is { Method: "AfterCardExhausted", ToOwner: true, FromEnergyVar: true }) ? Sts2State.Var(card, ValueKeys.Energy) : 0;

    /// <summary>How many times a card's AfterCardExhausted gains its energy (decision #536), as read from its code, and what was read, in words.</summary>
    internal sealed record ExhaustShape(SimExhaustTimes Times, string Text);

    /// <summary>The game's method a card asks how many times it would be played now (its enchantment's replays + 1, then Hook.ModifyCardPlayCount).</summary>
    internal const string PlayCountMethod = "GeneratePlayCount";

    /// <summary>
    /// How many times the card's own AfterCardExhausted gains its energy (decision #536), read from its code (beta's in the game, either branch's in
    /// the tests), never assumed:
    /// - one PlayerCmd.GainEnergy alone in a loop, the loop going round while a counter is below what its own CardModel.GeneratePlayCount(.., null) gave,
    ///   the counter set to 0 as the loop starts and going up by one each round (Drum of Battle's for (i = 0; i &lt; playCount; i++), each part read from
    ///   the code: decision #539, LoopStep.Counter): <see cref="SimExhaustTimes.PlayCount"/>, its energy once for each play that count gives;
    /// - one GainEnergy outside any loop, and no GeneratePlayCount: <see cref="SimExhaustTimes.Once"/>;
    /// - any other shape (a counter starting elsewhere, going up by another step, compared otherwise): <see cref="SimExhaustTimes.Unread"/>, with what
    ///   was read (the engine's gain is unknown there).
    /// </summary>
    internal static ExhaustShape ExhaustTimesOf(Type cardType, Func<MethodBase, List<CodeOp>> read)
    {
        var program = ProgramReader.Read(cardType, read, "AfterCardExhausted");
        var asks = ProgramReader.Body(cardType, "AfterCardExhausted") is { } body
            ? read(body).Count(instruction => instruction.IsCall && instruction.Member is { DeclaringType: nameof(CardModel), Name: PlayCountMethod })
            : 0;
        var gains = program.Commands.Where(command => command.Command.FullName == "PlayerCmd.GainEnergy").ToList();
        static bool IsPlayCount(ProgramValue value) => value.Parts().Any(part => part is ResultValue { Command: "CardModel." + PlayCountMethod, Arguments: [_, NullValue] });
        if (gains.Count == 1 && asks == 1 && program.Steps is [LoopStep { Body: [CommandStep only], Counter.CountsFromZeroByOne: true } loop] && only == gains[0]
            && loop.While?.Terms is [[{ Holds: true, Test: CompareValue { Operator: Comparison.Less } below }]] && IsPlayCount(below.Right) && !IsPlayCount(below.Left))
            return new ExhaustShape(SimExhaustTimes.PlayCount, $"its energy once for each play its own {PlayCountMethod}(CombatState, null) gives as it's exhausted");
        if (gains.Count == 1 && asks == 0 && program.Steps.Contains(gains[0]))
            return new ExhaustShape(SimExhaustTimes.Once, "its energy once as it's exhausted");
        return new ExhaustShape(SimExhaustTimes.Unread, $"its energy gain read as neither once nor once for each play its own {PlayCountMethod} gives: {program}"
            + string.Concat(program.Steps.OfType<LoopStep>().Select(loop => $"; its loop's counter {loop.Counter?.ToString() ?? "not read"}")));
    }

    private static readonly Dictionary<Type, ExhaustShape> Shapes = new();

    /// <summary>The installed game's <see cref="ExhaustTimesOf(Type, Func{MethodBase, List{CodeOp}})"/>, read once a launch (at the load: SimAdapter.ReadFightCode).</summary>
    internal static ExhaustShape ExhaustTimesOf(Type cardType)
    {
        lock (Shapes)
            if (Shapes.TryGetValue(cardType, out var known)) return known;
        ExhaustShape shape;
        try { shape = ExhaustTimesOf(cardType, RuntimeCode.Read); }
        catch (Exception exception) { shape = new ExhaustShape(SimExhaustTimes.Unread, "its AfterCardExhausted couldn't be read: " + exception.Message); }
        lock (Shapes) Shapes[cardType] = shape;
        return shape;
    }

    /// <summary>Whether the card gains energy in its own AfterCardExhausted (a shape to read: <see cref="ExhaustTimesOf(Type)"/>).</summary>
    internal static bool GainsAsExhausted(Type cardType) => CallsOf(cardType).Any(call => call.Method == "AfterCardExhausted");

    private static readonly Dictionary<(Type, string), List<Call>> Cache = new();

    /// <summary>Every call of a PlayerCmd energy command (GainEnergy, LoseEnergy) in the card's own methods (an async one's state machine included).</summary>
    internal static List<Call> CallsOf(Type cardType, string command = "GainEnergy")
    {
        lock (Cache)
            if (Cache.TryGetValue((cardType, command), out var cached)) return cached;
        var calls = new List<Call>();
        const BindingFlags all = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        foreach (var method in cardType.GetMethods(all))
        {
            var body = method.GetCustomAttribute<AsyncStateMachineAttribute>()?.StateMachineType
                .GetMethod(nameof(System.Runtime.CompilerServices.IAsyncStateMachine.MoveNext), BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public) ?? (MethodBase)method;
            List<CodeInstruction> code;
            try { code = Diagnostics.GameCode.Instructions(body); }
            catch { continue; }
            var at = new List<int>();
            for (var i = 0; i < code.Count; i++)
                if (code[i].operand is MethodInfo otherMethod && otherMethod.Name == command && otherMethod.DeclaringType?.Name == "PlayerCmd") at.Add(i);
            if (at.Count == 0) continue;
            var certain = Branches.OnEveryPath(code, at);
            for (var aim = 0; aim < at.Count; aim++)
            {
                // The arguments, pushed in order: the amount (base.DynamicVars.Energy...), then the player (base.Owner last).
                var before = code.Take(at[aim]).Reverse().Take(8).Select(codeInstruction => codeInstruction.operand as MethodInfo).Where(nextMethod => nextMethod != null).ToList();
                var toOwner = before.FirstOrDefault() is { Name: "get_Owner" } owner && typeof(CardModel).IsAssignableFrom(owner.DeclaringType);
                var fromVar = before.Any(nextMethod => nextMethod!.Name == "get_Energy" && nextMethod.DeclaringType?.Name == "DynamicVarSet");
                calls.Add(new Call(method.Name, certain[aim], toOwner, fromVar));
            }
        }
        lock (Cache) Cache[(cardType, command)] = calls;
        return calls;
    }

    /// <summary>A plain gain: one call, in OnPlay, on every way through it, the card's energy value, to its owner.</summary>
    internal static bool IsPlain(Type cardType) =>
        CallsOf(cardType) is [{ Method: "OnPlay", Certain: true, ToOwner: true, FromEnergyVar: true }];

}
