using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Runs;

namespace SpireQoL.Sim;

/// <summary>
/// The game's answers that go through its hooks (a card's keywords and cost, whether a creature can be hit, a card's play count), each asked once while a
/// board is read (decision #894). Every such question makes the game list every power, relic, potion, orb and card of every player anew
/// (CombatState.IterateHookListeners), and a board asks the same ones for each play it builds of a card, at each enemy. Nothing in the fight changes while
/// one read runs on the game's thread, so the first answer is every later one's. Nothing is kept past the read (<see cref="Open"/>'s scope), so there's
/// nothing to go stale; outside one, each question is asked of the game as it stands.
/// </summary>
internal sealed class BoardReads
{
    [ThreadStatic] private static BoardReads? _open;

    /// <summary>Tests only: every question asked of the game each time, to hold a board read with its answers kept to one read without.</summary>
    [ThreadStatic] internal static bool AskEachTime;

    private readonly Dictionary<Question, object?> _answers = new(Question.ByIdentity);

    /// <summary>Starts keeping the answers on this thread until the scope is disposed; inside an open one, that one goes on.</summary>
    public static Scope Open() => new(opens: _open == null && !AskEachTime);

    internal readonly struct Scope : IDisposable
    {
        private readonly bool _opened;

        internal Scope(bool opens)
        {
            _opened = opens;
            if (opens) _open = new BoardReads();
        }

        public void Dispose()
        {
            if (_opened) _open = null;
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
    /// asked again each time.
    /// </summary>
    public static T Once<TAbout, T>(string asked, TAbout about, Func<TAbout, T> read) where TAbout : class
    {
        if (_open is not { } open) return read(about);
        var question = new Question(asked, about, With: null, Number: 0);
        if (open._answers.TryGetValue(question, out var kept)) return (T)kept!;
        var answer = read(about);
        open._answers[question] = answer;
        return answer;
    }

    /// <summary>As <see cref="Once{TAbout,T}"/>, asked with another object and a number beside it.</summary>
    public static T Once<TAbout, TWith, T>(string asked, TAbout about, TWith with, int number, Func<TAbout, TWith, int, T> read) where TAbout : class where TWith : class
    {
        if (_open is not { } open) return read(about, with, number);
        var question = new Question(asked, about, with, number);
        if (open._answers.TryGetValue(question, out var kept)) return (T)kept!;
        var answer = read(about, with, number);
        open._answers[question] = answer;
        return answer;
    }

    /// <summary>The card's keywords, every source's (CardModel.Keywords: a new set each time it's asked).</summary>
    public static IReadOnlySet<CardKeyword> Keywords(CardModel card) => Once("Keywords", card, static asked => asked.Keywords);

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
        asked.Model.GetMethods(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public)
            .Any(method => method.Name == asked.Hook && method.DeclaringType != typeof(AbstractModel)));
}
