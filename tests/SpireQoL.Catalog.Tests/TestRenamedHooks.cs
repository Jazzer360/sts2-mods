using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.ValueProps;

// Models written for the tests, never in the game (OverrideParameterNameTests, decision #863): each class twice, the same code, once with the game's names
// for its hooks' parameters and once renamed, as another mod may write it. Read from their compiled code (RuntimeCode.Read), never made. In namespaces of
// the game's root, so the hook reader reads their hooks as a game class's.
namespace MegaCrit.TestRenamed.Named
{
    /// <summary>Flame Barrier's hook: hits back whoever hit its owner with a powered attack.</summary>
    internal sealed class Barrier : PowerModel
    {
        public override PowerType Type => PowerType.Buff;

        public override PowerStackType StackType => PowerStackType.Counter;

        public override async Task AfterDamageReceived(PlayerChoiceContext choiceContext, Creature target, DamageResult result, ValueProp props, Creature? dealer, CardModel? cardSource)
        {
            if (target == Owner && dealer != null && props.IsPoweredAttack()) await CreatureCmd.Damage(choiceContext, dealer, Amount, ValueProp.Unpowered, Owner);
        }
    }

    /// <summary>Its amount more on its owner's powered attacks (a plain, not async, hook).</summary>
    internal sealed class Edge : PowerModel
    {
        public override PowerType Type => PowerType.Buff;

        public override PowerStackType StackType => PowerStackType.Counter;

        public override decimal ModifyDamageAdditive(Creature? target, decimal amount, ValueProp props, Creature? dealer, CardModel? cardSource, CardPlay? cardPlay) =>
            dealer == Owner && props.IsPoweredAttack() ? Amount : 0m;
    }

    /// <summary>One less of each debuff applied to its owner (a Try hook: its answer and its out amount).</summary>
    internal sealed class Ward : PowerModel
    {
        public override PowerType Type => PowerType.Buff;

        public override PowerStackType StackType => PowerStackType.Counter;

        public override bool TryModifyPowerAmountReceived(PowerModel canonicalPower, Creature target, decimal amount, Creature? applier, out decimal modifiedAmount)
        {
            if (target != Owner || canonicalPower.GetTypeForAmount(amount) != PowerType.Debuff)
            {
                modifiedAmount = amount;
                return false;
            }
            modifiedAmount = amount - 1m;
            return true;
        }
    }

    /// <summary>Flashes as its owner plays an Attack (a plain hook on the play).</summary>
    internal sealed class Tally : RelicModel
    {
        public override RelicRarity Rarity => RelicRarity.Common;

        public override Task BeforeCardPlayed(CardPlay cardPlay)
        {
            if (cardPlay.Card.Owner == Owner && cardPlay.Card.Type == CardType.Attack) Flash();
            return Task.CompletedTask;
        }
    }
}

namespace MegaCrit.TestRenamed.Renamed
{
    /// <summary>Named.Barrier, its parameters renamed.</summary>
    internal sealed class Barrier : PowerModel
    {
        public override PowerType Type => PowerType.Buff;

        public override PowerStackType StackType => PowerStackType.Counter;

        public override async Task AfterDamageReceived(PlayerChoiceContext context, Creature victim, DamageResult hit, ValueProp kind, Creature? attacker, CardModel? source)
        {
            if (victim == Owner && attacker != null && kind.IsPoweredAttack()) await CreatureCmd.Damage(context, attacker, Amount, ValueProp.Unpowered, Owner);
        }
    }

    /// <summary>Named.Edge, its parameters renamed.</summary>
    internal sealed class Edge : PowerModel
    {
        public override PowerType Type => PowerType.Buff;

        public override PowerStackType StackType => PowerStackType.Counter;

        public override decimal ModifyDamageAdditive(Creature? victim, decimal given, ValueProp kind, Creature? attacker, CardModel? source, CardPlay? play) =>
            attacker == Owner && kind.IsPoweredAttack() ? Amount : 0m;
    }

    /// <summary>Named.Ward, its parameters renamed (its out parameter too).</summary>
    internal sealed class Ward : PowerModel
    {
        public override PowerType Type => PowerType.Buff;

        public override PowerStackType StackType => PowerStackType.Counter;

        public override bool TryModifyPowerAmountReceived(PowerModel power, Creature whom, decimal given, Creature? giver, out decimal changed)
        {
            if (whom != Owner || power.GetTypeForAmount(given) != PowerType.Debuff)
            {
                changed = given;
                return false;
            }
            changed = given - 1m;
            return true;
        }
    }

    /// <summary>Named.Tally, its parameter renamed.</summary>
    internal sealed class Tally : RelicModel
    {
        public override RelicRarity Rarity => RelicRarity.Common;

        public override Task BeforeCardPlayed(CardPlay play)
        {
            if (play.Card.Owner == Owner && play.Card.Type == CardType.Attack) Flash();
            return Task.CompletedTask;
        }
    }
}
