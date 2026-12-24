using System.Collections.Concurrent;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Hooks;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Runs;
using Sts2Mods.Core.Game;
using Sts2Mods.Core.Ui;

namespace SpireQoL.Sim;

/// <summary>
/// The game's answers that go through its hooks (a card's keywords and cost, whether a creature can be hit, a card's play count), each asked once while
/// nothing in the fight changes (decisions #894, #899). Every such question makes the game list every power, relic, potion, orb and card of every player
/// anew (CombatState.IterateHookListeners), and a board asks the same ones for each play it builds of a card, at each enemy. Two times are such a while:
/// the mod's frame run (OverlayHost.InFrameRun), whose every feature, board read and play of the hand shares the answers, and one read of the board in a
/// game callback (<see cref="Open"/>'s scope), where the board may have just changed. Nothing is kept past either, so there's nothing to go stale; outside
/// both, each question is asked of the game as it stands.
/// </summary>
internal sealed class BoardReads
{
    /// <summary>The answers being kept on this thread; null: none are.</summary>
    [ThreadStatic] private static BoardReads? _open;
    /// <summary>The last ones, emptied, for the next time: a frame run makes none of its own.</summary>
    [ThreadStatic] private static BoardReads? _spare;

    /// <summary>Tests only: every question asked of the game each time, to hold a board read with its answers kept to one read without.</summary>
    [ThreadStatic] internal static bool AskEachTime;

    private readonly Dictionary<Question, object?> _answers = new(Question.ByIdentity);

    static BoardReads() => OverlayHost.FrameRunOver += Close;

    /// <summary>Starts keeping the answers on this thread until the scope is disposed; inside an open one, or the frame's run, that one goes on.</summary>
    public static Scope Open() => new(opens: Kept() == null && !AskEachTime);

    /// <summary>The answers kept now: an open scope's, or the frame run's from its first question on.</summary>
    private static BoardReads? Kept() => _open ?? (OverlayHost.InFrameRun && !AskEachTime ? Begin() : null);

    private static BoardReads Begin()
    {
        var begun = _open = _spare ?? new BoardReads();
        _spare = null;
        return begun;
    }

    private static void Close()
    {
        if (_open is not { } over) return;
        over._answers.Clear();
        (_open, _spare) = (null, over);
    }

    internal readonly struct Scope : IDisposable
    {
        private readonly bool _opened;

        internal Scope(bool opens)
        {
            _opened = opens;
            if (opens) Begin();
        }

        public void Dispose()
        {
            if (_opened) Close();
        }
    }

    /// <summary>What's asked: which question, about which of the game's objects (each by its identity), and a number it's asked with.</summary>
    private readonly record struct Question(string Asked, object About, object? With, int Number)
    {
        public static readonly IEqualityComparer<Question> ByIdentity = new Comparer();

        private sealed class Comparer : IEqualityComparer<Question>
        {
            public bool Equals(Question one, Question other) =>
                ReferenceEquals(one.About, other.About) && ReferenceEquals(one.With, other.With) && one.Number == other.Number && one.Asked == other.Asked;

            public int GetHashCode(Question question) =>
                HashCode.Combine(question.Asked, RuntimeHelpers.GetHashCode(question.About), RuntimeHelpers.GetHashCode(question.With), question.Number);
        }
    }

    /// <summary>
    /// <paramref name="read"/>'s answer about <paramref name="about"/>, asked once a read (<paramref name="asked"/>: the question's name). One that throws is
    /// asked again each time, and so is one that missed a member of the game's (Sts2State.MissedReads): it's a guess, and each play built from it is
    /// marked unknown by the read that failed while it was built (Sts2State.TrackReads), not only the first.
    /// </summary>
    public static T Once<TAbout, T>(string asked, TAbout about, Func<TAbout, T> read) where TAbout : class
    {
        if (Kept() is not { } open) return read(about);
        var question = new Question(asked, about, With: null, Number: 0);
        if (open._answers.TryGetValue(question, out var kept)) return (T)kept!;
        var missed = Sts2State.MissedReads;
        var answer = read(about);
        if (Sts2State.MissedReads == missed) open._answers[question] = answer;
        return answer;
    }

    /// <summary>As <see cref="Once{TAbout,T}"/>, asked with another object and a number beside it.</summary>
    public static T Once<TAbout, TWith, T>(string asked, TAbout about, TWith with, int number, Func<TAbout, TWith, int, T> read) where TAbout : class where TWith : class
    {
        if (Kept() is not { } open) return read(about, with, number);
        var question = new Question(asked, about, with, number);
        if (open._answers.TryGetValue(question, out var kept)) return (T)kept!;
        var missed = Sts2State.MissedReads;
        var answer = read(about, with, number);
        if (Sts2State.MissedReads == missed) open._answers[question] = answer;
        return answer;
    }

    /// <summary>
    /// The card's keywords, every source's (CardModel.Keywords: a new set each time it's asked). Worked out as the game does (CardModel.GetKeywordsWithSources:
    /// its own, then every listener's TryModifyKeywordsInCombat), asking only the listeners whose class has that hook, hardly any (Hex, Phantom Blades): the
    /// game lists the whole fight for each card. Where any mod patched the game's own way, the game is asked (<see cref="Unpatched"/>).
    /// </summary>
    public static IReadOnlySet<CardKeyword> Keywords(CardModel card) => Once("Keywords", card, static asked =>
    {
        if (Kept() == null || asked.IsCanonical || !AsTheGameAsks(asked)) return asked.Keywords;
        var own = asked.GetKeywordsWithSources(KeywordSources.Local);
        var passes = Once("KeywordPasses", asked.CombatState!, static fight => Listeners(fight).Where(model => SimAdapter.KeywordPassOf(model.GetType())).ToList());
        if (passes.Count == 0) return own;
        var keywords = new HashSet<CardKeyword>(own);
        foreach (var listener in passes) listener.TryModifyKeywordsInCombat(asked, keywords);
        return keywords;
    });

    /// <summary>The card stays in hand as this turn ends (CardModel.ShouldRetainThisTurn): Retain among its keywords, or a single turn's.</summary>
    public static bool Retains(CardModel card)
    {
        if (Kept() == null) return card.ShouldRetainThisTurn;
        return Keywords(card).Contains(CardKeyword.Retain) || (AsTheGameAsks(card) ? RetainForTheTurn(card) : card.ShouldRetainThisTurn);
    }

    /// <summary>The card plays itself when discarded this turn (CardModel.IsSlyThisTurn): Sly among its keywords, or a single turn's.</summary>
    public static bool Sly(CardModel card)
    {
        if (Kept() == null) return card.IsSlyThisTurn;
        return Keywords(card).Contains(CardKeyword.Sly) || (AsTheGameAsks(card) ? SlyForTheTurn(card) : card.IsSlyThisTurn);
    }

    // CardModel's single-turn Retain and Sly (Expertise, Hand Trick), asked beside its keyword by ShouldRetainThisTurn and IsSlyThisTurn, through the
    // runtime's accessors as BoardProbe's are: those two ask the card's keywords again.
    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "_hasSingleTurnRetain")]
    private static extern ref bool RetainForTheTurn(CardModel card);
    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "_hasSingleTurnSly")]
    private static extern ref bool SlyForTheTurn(CardModel card);

    /// <summary>The card is in a fight where its keywords, Retain and Sly are answered by the game's own code, asked once a fight.</summary>
    private static bool AsTheGameAsks(CardModel card) => card.CombatState is { } combat && (bool)GamesOwn.GetValue(combat, static _ => Unpatched());

    private static readonly ConditionalWeakTable<ICombatState, object> GamesOwn = new();

    /// <summary>The game's methods a card's keywords, Retain and Sly are asked through, none of them patched by any mod.</summary>
    internal static bool Unpatched() => AskedThrough.All(method => Harmony.GetPatchInfo(method) is not { } patches || patches.Owners.Count == 0);

    private static readonly MethodBase[] AskedThrough =
    {
        AccessTools.PropertyGetter(typeof(CardModel), nameof(CardModel.Keywords)),
        AccessTools.PropertyGetter(typeof(CardModel), nameof(CardModel.ShouldRetainThisTurn)),
        AccessTools.PropertyGetter(typeof(CardModel), nameof(CardModel.IsSlyThisTurn)),
        AccessTools.Method(typeof(CardModel), nameof(CardModel.GetKeywordsWithSources)),
        AccessTools.Method(typeof(Hook), nameof(Hook.ModifyKeywordsInCombat)),
    };

    /// <summary>The energy a play of the card spends now (CardEnergyCost.GetAmountToSpend).</summary>
    public static int EnergyToSpend(CardModel card) => Once("EnergyToSpend", card, static asked => asked.EnergyCost.GetAmountToSpend());

    /// <summary>The card costs energy or stars now, every modifier in (CardModel.CostsEnergyOrStars).</summary>
    public static bool CostsEnergyOrStars(CardModel card) => Once("CostsEnergyOrStars", card, static asked => asked.CostsEnergyOrStars(includeGlobalModifiers: true));

    /// <summary>The creature can be hit now (Creature.IsHittable: Hook.ShouldAllowHitting).</summary>
    public static bool Hittable(Creature creature) => Once("Hittable", creature, static asked => asked.IsHittable);

    /// <summary>The fight's hook listeners, in the game's order (CombatState.IterateHookListeners).</summary>
    public static IReadOnlyList<AbstractModel> Listeners(ICombatState combat) => Once("Listeners", combat, static asked => asked.IterateHookListeners().ToList());

    /// <summary>The run's hook listeners in a fight (RunState.IterateHookListeners: each deck's cards first), in the game's order.</summary>
    public static IReadOnlyList<AbstractModel> Listeners(IRunState run, ICombatState combat) =>
        Once("RunListeners", run, combat, number: 0, static (asked, fight, _) => asked.IterateHookListeners(fight).ToList());

    /// <summary>A listener of the fight's answers <paramref name="hook"/> with code of its own.</summary>
    public static bool Listening(ICombatState combat, string hook) =>
        Once(hook, combat, combat, number: 0, (asked, _, _) => Listeners(asked).Any(model => Answers(model.GetType(), hook)));

    /// <summary>Of the run's listeners, those the simulator has no model of whose class answers damage: each one's own term of a hit (SimReaders.Damage).</summary>
    public static IReadOnlyList<AbstractModel> UnmodelledDamage(IRunState run, ICombatState combat) =>
        Once("UnmodelledDamage", run, combat, number: 0, static (asked, fight, _) => Unmodelled(Listeners(asked, fight), DamageHooks));

    /// <summary>Of the fight's listeners, those the simulator has no model of whose class answers block (SimReaders.Block).</summary>
    public static IReadOnlyList<AbstractModel> UnmodelledBlock(ICombatState combat) =>
        Once("UnmodelledBlock", combat, static asked => Unmodelled(Listeners(asked), BlockHooks));

    private static readonly string[] DamageHooks =
        { nameof(AbstractModel.ModifyDamageAdditive), nameof(AbstractModel.ModifyDamageMultiplicative), "ModifyDamageMultiplicativeLate", nameof(AbstractModel.ModifyDamageCap) };

    private static readonly string[] BlockHooks = { nameof(AbstractModel.ModifyBlockAdditive), nameof(AbstractModel.ModifyBlockMultiplicative) };

    private static IReadOnlyList<AbstractModel> Unmodelled(IReadOnlyList<AbstractModel> listeners, string[] hooks) =>
        listeners.Where(model => !SimModels.Has(SimReaders.ModelName(model)) && hooks.Any(hook => Answers(model.GetType(), hook))).ToList();

    private static readonly ConcurrentDictionary<(Type Model, string Hook), bool> Answered = new();

    /// <summary>The class answers <paramref name="hook"/> itself (its own method or a base class's below AbstractModel, whose own changes nothing).</summary>
    internal static bool Answers(Type model, string hook) => Answered.GetOrAdd((model, hook), static asked =>
        asked.Model.GetMethods(BindingFlags.Instance | BindingFlags.Public)
            .Any(method => method.Name == asked.Hook && method.DeclaringType != typeof(AbstractModel)));
}
