namespace SpireQoL.Sim;

/// <summary>
/// What a projection's skipped commands set off (decision #867): a projection goes past a body whose commands change only what it doesn't follow
/// (decision #308), and past the players' hand's draw (decision #306), but those commands tell the board's listeners, and a listener's answer may change
/// what it follows. Where the projection asks for it (SimState.ListenersOfSkipsUnknown), a listener on the board that hears one and whose code there may
/// change what it follows makes the state unknown, with why.
/// </summary>
public static partial class SimEngine
{
    /// <summary>
    /// A command a projection went past told <paramref name="tells"/> (SkipListening, decision #867), for <paramref name="owner"/>, from
    /// <paramref name="source"/>'s code (<paramref name="powerTold"/>: the power class whose change the power hooks among them are about, its PowerTold,
    /// decision #882; null where none is): every listener on the board that hears one of them, in turn what each sets off, and the first whose code there
    /// may change what a projection follows (or can't be read) leaves the state unknown. A listener that hears only its owner's events (SkipListener.OwnersOnly)
    /// hears only what can be about its owner (<paramref name="about"/>, decision #911); one that hears only its own changes (OnlyItsOwn), only its own
    /// class's, at every hop (decisions #875, #882: the source's PowerTold for what the source tells, the listener's for what a listener tells in turn; SkipListening.AnyPower: any class's); one
    /// that doesn't hear the hand's draw (NotOnTheHandDraw), nothing of
    /// <paramref name="handDraw"/>'s (the players' hand's draw as their turn starts, decision #871). Where the source is a draw of at most
    /// <paramref name="draws"/> cards, a listener whose code there counts down a field once a card drawn (ReadModel.CountdownOf: Cacophony's Cards) and can't
    /// reach 0 in that many is followed: its count lowered, and the state known (decision #874). <paramref name="listenersOf"/>: each hook's listeners
    /// (SimModels.SkipListenersOf, the game's code read: skip-listeners.json). Where the source is a draw (<paramref name="aDraw"/>, the hand's included), a
    /// listener that hears only a card moved into the run's deck (SkipListener.OnlyIntoTheDeck: Book of Five Rings', decision #878) hears none of it, nor
    /// anything of a source, or of a listener's code in turn, whose commands move none there (<paramref name="notIntoTheDeck"/>, NotIntoTheDeck: decision #905).
    /// A draw is its player's. <paramref name="always"/>: asked in every projection, what's shown too (a replayed card's steps left out: decision #928). What a listener tells in turn is about whom its own code there acts on (SkipListener.About), for each creature it's on.
    /// </summary>
    internal static void SkipHeard(SimState state, IReadOnlyList<string>? tells, int owner, string source, string? powerTold, bool handDraw = false, int draws = 0,
        Func<string, IReadOnlyList<SkipListener>>? listenersOf = null, bool aDraw = false, bool notIntoTheDeck = false, SkipAbout about = SkipAbout.Anyone, bool always = false)
    {
        if (!state.ListenersOfSkipsUnknown && !always || state.Unmodelled != null || tells is not { Count: > 0 }) return;
        if (tells.Contains(SkipListening.NotRead))
        {
            state.Unmodelled = $"what {source} sets off isn't read from the game's code, and a projection goes past it";
            return;
        }
        var board = ListenersOnBoard(state);
        listenersOf ??= SimModels.SkipListenersOf;
        // Each hook with whether the source itself tells it (the hand's draw's own AfterCardDrawn) or a listener does in turn (Iteration's draw, not the hand's),
        // the power class a power's hook it carries is about (decisions #875, #882: the teller's PowerTold, read from the commands its code calls),
        // whether its commands may move a card into a run's deck (decision #905), and whom it can be about (decision #911).
        var intoTheDeck = !(aDraw || handDraw || notIntoTheDeck);
        var whose = new SkipSubject(aDraw || handDraw ? SkipAbout.ItsOwner : about, owner);
        var heard = new HashSet<(string Hook, bool FromSource, string? Power, bool IntoTheDeck, SkipSubject Whose)>(tells.Select(hook => (hook, true, powerTold, intoTheDeck, whose)));
        var waiting = new Queue<(string Hook, bool FromSource, string? Power, bool IntoTheDeck, SkipSubject Whose)>(heard);
        while (waiting.Count > 0)
        {
            var (hook, fromSource, power, movesIntoTheDeck, subject) = waiting.Dequeue();
            foreach (var listener in listenersOf(hook))
            {
                if (listener.OnlyItsOwn && power != listener.Name && power != SkipListening.AnyPower) continue;
                if (listener.NotOnTheHandDraw && handDraw && fromSource) continue;
                if (listener.OnlyIntoTheDeck && !movesIntoTheDeck) continue;
                var owners = board.Where(each => each.Name == listener.Name && (!listener.OwnersOnly || subject.MayBe(each.Owner))).Select(each => each.Owner).ToList();
                if (owners.Count == 0) continue;
                if (listener.Follows || listener.Tells?.Contains(SkipListening.NotRead) == true)
                {
                    if (fromSource && draws > 0 && listener.Tells == null && CountsDownPastTheDraw(state, listener.Name, hook, owners, draws)) continue;
                    state.Unmodelled = $"{listener.Name} hears {hook}, which {source} sets off where a projection goes past it";
                    return;
                }
                foreach (var next in listener.Tells ?? Array.Empty<string>())
                    foreach (var listenersOwner in owners.Distinct())
                    {
                        var told = (next, false, listener.PowerTold, !listener.NotIntoTheDeck, new SkipSubject(listener.About, listenersOwner));
                        if (heard.Add(told)) waiting.Enqueue(told);
                    }
            }
        }
    }

    /// <summary>Whom an event a skipped command sets off can be about (decision #911): <paramref name="About"/> of the code of <paramref name="Owner"/>'s that called it.</summary>
    private readonly record struct SkipSubject(SkipAbout About, int Owner)
    {
        public bool MayBe(int creature) => About == SkipAbout.Anyone || creature == Owner || About == SkipAbout.ItsOwnerOrEnemies && Who.IsEnemy(creature);
    }

    /// <summary>The hooks Hook.AfterCardDrawn tells once for each card a draw draws (CardPileCmd.Draw's loop, decompile v0.115.0, main the same).</summary>
    private static readonly HashSet<string> OncePerCardDrawn = new(StringComparer.Ordinal) { nameof(HookName.AfterCardDrawnEarly), nameof(HookName.AfterCardDrawn) };

    /// <summary>
    /// A draw a projection leaves out, of at most <paramref name="draws"/> cards, told <paramref name="hook"/> once a card to <paramref name="listener"/> on
    /// each of <paramref name="owners"/> (decision #874): where its code there counts down a field (Cacophony's Cards) that no instance's can bring to 0 in
    /// that many, each count is lowered (ReadModel.CountsDownWithoutActing) and the draw sets off nothing of its: true.
    /// </summary>
    private static bool CountsDownPastTheDraw(SimState state, string listener, string hook, List<int> owners, int draws)
    {
        if (!OncePerCardDrawn.Contains(hook)) return false;
        var model = SimModels.Get(listener) as ReadModel;
        var name = EnumNames.Parse<HookName>(hook);
        if (model == null) return false;
        foreach (var owner in owners)
            if (!model.CountsDownWithoutActing(state, owner, name, draws)) return false;
        return true;
    }

    /// <summary>The board's listeners a projection's skipped commands may tell (Hook's listeners as the simulator holds them): each power, relic and monster class, by its owner.</summary>
    private static List<(string Name, int Owner)> ListenersOnBoard(SimState state)
    {
        var board = new List<(string Name, int Owner)>();
        foreach (var id in state.PlayerIds)
        {
            var player = state.Player(id)!;
            foreach (var entry in player.Powers.Items) board.Add((entry.Name.Name, id));
            foreach (var entry in player.Relics.Items) board.Add((entry.Name.Name, id));
            foreach (var kind in PetKinds)
                foreach (var entry in player.PetPowers(kind).Items) board.Add((entry.Name.Name, Who.PetOf(id, kind)));
        }
        foreach (var enemy in state.Enemies)
        {
            if (!enemy.Alive) continue;
            foreach (var entry in enemy.Powers.Items) board.Add((entry.Name.Name, enemy.Id));
            if (enemy.Monster.Length > 0) board.Add((enemy.Monster, enemy.Id));
        }
        return board;
    }
}
