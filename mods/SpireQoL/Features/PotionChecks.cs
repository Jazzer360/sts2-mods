using MegaCrit.Sts2.Core.Models;
using SpireQoL.Sim;

namespace SpireQoL.Features;

/// <summary>
/// The potions you drank whose tags wait to be compared with what the game did, each a second after it was logged as used (PotionTabsFeature). Several can
/// wait at once: a second potion drunk within that second is a check of its own, and what it sets off is never counted as the first one's.
/// </summary>
internal sealed class PotionChecks
{
    /// <summary>The frames a potion waits, for its relics to have flashed.</summary>
    internal const int Frames = 60;

    /// <summary>
    /// A potion's tags as a pending check holds them: the tabs it had, each potion-listening relic's flashes as of the frame before, and as the next potion's
    /// use began (null: none has), the cards a full hand turned away during its use (null where its start wasn't seen), what its outcomes give (null where
    /// its use wasn't searched), whether you skipped the card it offered (its outcome where you skip is the one held), why the hand's count isn't compared
    /// (null where it is), and the search that gives what its outcomes give, with its aim, where it was drunk before its tag's was over (decision #901: read
    /// as it's compared, a second later).
    /// </summary>
    internal sealed record Check(PotionModel Potion, List<string> Tabs, IReadOnlyDictionary<RelicModel, int> Flashes, Dictionary<string, (bool Every, bool Any)>? Expected = null,
        int? TurnedAway = null, HandFullOutcome? HandFull = null, string? HandFullUnchecked = null, bool SkippedItsPick = false, SimJob? HandFullSearch = null, int HandFullAim = Who.You)
    {
        public IReadOnlyDictionary<RelicModel, int>? FlashesByTheNext { get; init; }

        /// <summary>The relic flashed for this potion: more flashes than before it, up to the next one's use, or <paramref name="now"/>.</summary>
        public bool Flashed(RelicModel relic, int now) =>
            (FlashesByTheNext != null && FlashesByTheNext.TryGetValue(relic, out var byTheNext) ? byTheNext : now) > Flashes.GetValueOrDefault(relic);
    }

    private readonly List<(Check Check, int Waited)> _waiting = new();

    public void Add(Check check) => _waiting.Add((check, Waited: 0));

    /// <summary>Another potion's use begins: what flashes from here on is its own, for every check waiting that no earlier use closed.</summary>
    public void NextBegins(IReadOnlyDictionary<RelicModel, int> flashes)
    {
        for (var i = 0; i < _waiting.Count; i++)
            if (_waiting[i].Check.FlashesByTheNext == null) _waiting[i] = (_waiting[i].Check with { FlashesByTheNext = flashes }, _waiting[i].Waited);
    }

    /// <summary>The oldest check that has waited its second, taken out; null: none has.</summary>
    public Check? Due()
    {
        if (_waiting.Count == 0 || _waiting[0].Waited < Frames) return null;
        var due = _waiting[0].Check;
        _waiting.RemoveAt(0);
        return due;
    }

    /// <summary>One more frame for each check waiting.</summary>
    public void Wait()
    {
        for (var i = 0; i < _waiting.Count; i++) _waiting[i] = (_waiting[i].Check, _waiting[i].Waited + 1);
    }
}
