using System.Text.RegularExpressions;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Cards;
using MegaCrit.Sts2.Core.Models.Events;

namespace SpireQoL.Catalog.Tests;

/// <summary>Where a case's power is: on you, or on the enemy the card is aimed at.</summary>
internal enum PowerOn { You, Enemy }

/// <summary>
/// One case of the sweep: a card played on a board, alone or with a power or a relic on it. Everything about it comes from its name (<see cref="ToString"/>):
/// the board, the target, the seed and the power's amount are picked from the names of what's in it, so the same case plays the same way each time,
/// and a line of a failure is all it takes to play it again.
/// </summary>
internal sealed record PlayCase(CardModel Card, bool Upgraded, PlayBoard Board, PowerModel? Power = null, PowerOn On = PowerOn.You, RelicModel? Relic = null, int Seed = 1)
{
    public override string ToString() =>
        $"{Card.GetType().Name}{(Upgraded ? "+" : "")} [{Board.Name}]{(Power != null ? $" {Power.GetType().Name} on {On}" : "")}{(Relic != null ? $" {Relic.GetType().Name}" : "")}{(Seed != 1 ? $" seed {Seed}" : "")}";

    public PlayCheck Run()
    {
        // A power a monster gives itself is on that monster: its code may ask it.
        var owner = Power != null && On == PowerOn.Enemy ? PowerReach.MonsterOf(Power) : null;
        using var fight = Board.Fight(Card, $"SEED{Seed}", owner);
        var roll = StableHash(ToString());
        var target = fight.Combat.Enemies[owner != null ? 0 : (int)(roll % (uint)fight.Combat.Enemies.Count)];
        if (Relic != null)
        {
            var relic = Relic.ToMutable();
            fight.Me.AddRelicInternal(relic, silent: true);
            // What it does as a fight begins (a pet's arrival, its use this fight not spent).
            HeadlessFight.Finished(relic.AfterRoomEntered(fight.Run.CurrentRoom!));
            HeadlessFight.Finished(relic.BeforeCombatStart());
        }
        if (Power != null)
            fight.Apply(Power, On == PowerOn.You ? fight.Me.Creature : target, Power.StackType == MegaCrit.Sts2.Core.Entities.Powers.PowerStackType.Single ? 1 : 1 + (int)(roll / 7 % 3));
        var played = fight.Add(Card, upgraded: Upgraded);
        if (played is MadScience science) Tinker(science, roll);
        return PlayAgainstTheGame.Check(fight, played, played.TargetType == TargetType.AnyEnemy ? target : null);
    }

    /// <summary>What the event that gives it makes it (TinkerTime: a type, then one of that type's three riders): it's nothing without them.</summary>
    internal static void Tinker(MadScience science, uint roll)
    {
        var type = (int)(roll / 3 % 3);
        science.TinkerTimeType = (CardType)((int)CardType.Attack + type);
        science.TinkerTimeRider = (TinkerTime.RiderEffect)((int)TinkerTime.RiderEffect.Sapping + type * 3 + (int)(roll / 11 % 3));
    }

    /// <summary>A hash of a name that's the same in every run (string.GetHashCode isn't).</summary>
    public static uint StableHash(string text)
    {
        var hash = 2166136261u;
        foreach (var character in text) hash = (hash ^ character) * 16777619u;
        return hash ^ hash >> 13;
    }
}

/// <summary>The cases, in an order that never changes: every card on every board, then each with every power and relic whose code reacts to a play.</summary>
internal static class PlaySweep
{
    public static IEnumerable<CardModel> Cards => ModelDb.AllCards.OrderBy(card => card.GetType().Name, StringComparer.Ordinal);

    public static IEnumerable<PlayCase> CardsAlone(int seeds = 1) =>
        from card in Cards
        from upgraded in card.IsUpgradable ? new[] { false, true } : new[] { false }
        from board in PlayBoard.All
        from seed in Enumerable.Range(1, seeds)
        select new PlayCase(card, upgraded, board, Seed: seed);

    /// <summary>Every card with every power that reacts to a play, on you and on the enemy it's aimed at, where a fight can put it there (PowerReach): the board and the upgrade picked by the pair.</summary>
    public static IEnumerable<PlayCase> WithPowers() =>
        from power in ModelDb.AllPowers.Where(power => ReactsToPlays(power.GetType())).OrderBy(power => power.GetType().Name, StringComparer.Ordinal)
        let sides = PowerReach.SidesOf(power)
        from card in Cards
        from side in new[] { PowerOn.You, PowerOn.Enemy }
        where sides.Contains(side == PowerOn.You ? CombatSide.Player : CombatSide.Enemy)
        let roll = PlayCase.StableHash($"{card.GetType().Name} {power.GetType().Name} {side}")
        select new PlayCase(card, card.IsUpgradable && roll % 2 == 0, PlayBoard.All[roll / 2 % PlayBoard.All.Length], power, side);

    public static IEnumerable<PlayCase> WithRelics() =>
        from relic in ModelDb.AllRelics.Where(relic => ReactsToPlays(relic.GetType())).OrderBy(relic => relic.GetType().Name, StringComparer.Ordinal)
        from card in Cards
        let roll = PlayCase.StableHash($"{card.GetType().Name} {relic.GetType().Name}")
        select new PlayCase(card, card.IsUpgradable && roll % 2 == 0, PlayBoard.All[roll / 2 % PlayBoard.All.Length], Relic: relic);

    /// <summary>
    /// Its code overrides a hook a play can run: any of the game's hooks (AbstractModel's and PowerModel's Before..., After..., Modify..., TryModify...
    /// and Should...) but those of a turn's start or end, the hand's flush, a potion, or outside a fight.
    /// </summary>
    public static bool ReactsToPlays(Type model)
    {
        for (var type = model; type != null && type != typeof(PowerModel) && type != typeof(RelicModel) && type != typeof(AbstractModel); type = type.BaseType)
            foreach (var method in type.GetMethods(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.DeclaredOnly))
                if (method.IsVirtual && method.GetBaseDefinition().DeclaringType is { } declared && (declared == typeof(AbstractModel) || declared == typeof(PowerModel))
                    && Hook.IsMatch(method.Name) && !NotInAPlay.IsMatch(method.Name))
                    return true;
        return false;
    }

    private static readonly Regex Hook = new("^(Before|After|Modify|TryModify|Should)", RegexOptions.Compiled);

    private static readonly Regex NotInAPlay = new("Turn|Flush|Phase|Potion|Combat(Start|End|Victory)|Room|Reward|Map|Rest|Merchant|Shop|Act(Entered|Change)|Gold|Obtained|Deck|EnergyReset|HandDraw|MaxEnergy|BlockClear"
                                                       , RegexOptions.Compiled);
}
