using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.ValueProps;

// In the game's card namespace, so the hook reader reads them as game cards (HookReader.Cards: the classes of MegaCrit.Sts2.Core.Models.Cards). Never in
// the game's own model list (GameModels and CoverageLedger.ModelTypes read the game's assembly only).
namespace MegaCrit.Sts2.Core.Models.Cards;

/// <summary>
/// Takes gold as its owner's turn ends in hand, as Debt does (PlayerCmd.LoseGold, which no step follows): a card acting in hand whose code there isn't read,
/// and isn't reviewed (decision #510). Written for the tests, never in the game; read from its compiled code (RuntimeCode.Read), never made.
/// </summary>
public sealed class GoldLeech : CardModel
{
    public override int MaxUpgradeLevel => 0;

    public override bool HasTurnEndInHandEffect => true;

    public GoldLeech()
        : base(-1, CardType.Curse, CardRarity.Curse, TargetType.None)
    {
    }

    protected override async Task OnTurnEndInHand(PlayerChoiceContext choiceContext) => await PlayerCmd.LoseGold(5m, Owner);
}

/// <summary>
/// Burns its owner in hand as Burn does, but only once upgraded (HasTurnEndInHandEffect isn't a constant): whether a copy acts there isn't read
/// (decision #510). Written for the tests, never in the game.
/// </summary>
public sealed class FickleBurn : CardModel
{
    public override int MaxUpgradeLevel => 0;

    protected override IEnumerable<DynamicVar> CanonicalVars => new[] { new DamageVar(2m, ValueProp.Unpowered | ValueProp.Move) };

    public override bool HasTurnEndInHandEffect => IsUpgraded;

    public FickleBurn()
        : base(-1, CardType.Status, CardRarity.Status, TargetType.None)
    {
    }

    protected override async Task OnTurnEndInHand(PlayerChoiceContext choiceContext) => await CreatureCmd.Damage(choiceContext, Owner.Creature, DynamicVars.Damage, this, null);
}
