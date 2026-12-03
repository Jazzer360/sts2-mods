using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.Models;

// In a namespace of the game's root, so the hook reader reads its hooks as a game class's (HookReader.RunHooks reads only MegaCrit classes').
namespace MegaCrit.TestRelics;

/// <summary>
/// Flashes as its owner plays a rare card (BeforeCardPlayed on the card's rarity, a test the reader has no fact for): an unknown flash, as Chemical X's
/// was before its X-cost test was read (decision #489). Written for the tests, never in the game; read from its compiled code (RuntimeCode.Read), never made.
/// </summary>
internal sealed class RareGlint : RelicModel
{
    public override RelicRarity Rarity => RelicRarity.Common;

    public override Task BeforeCardPlayed(CardPlay cardPlay)
    {
        if (cardPlay.Card.Owner == Owner && cardPlay.Card.Rarity == CardRarity.Rare) Flash();
        return Task.CompletedTask;
    }
}

/// <summary>
/// Stings its owner from the card they played (AfterCardPlayed: CreatureCmd.Damage(ctx, Owner.Creature, 3, Unpowered, cardPlay.Card, cardPlay), the overload whose
/// dealer is its cardSource's owner): a damage from a card no step follows, so a gap, never read as having no dealer (decision #507). Written for the tests,
/// never in the game; read from its compiled code (RuntimeCode.Read), never made.
/// </summary>
internal sealed class CardSting : RelicModel
{
    public override RelicRarity Rarity => RelicRarity.Common;

    public override async Task AfterCardPlayed(MegaCrit.Sts2.Core.GameActions.Multiplayer.PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        if (cardPlay.Card.Owner == Owner)
            await MegaCrit.Sts2.Core.Commands.CreatureCmd.Damage(choiceContext, Owner.Creature, 3m, MegaCrit.Sts2.Core.ValueProps.ValueProp.Unpowered, cardPlay.Card, cardPlay);
    }
}

/// <summary>The same sting from no card (cardSource null): no dealer, read whole (decision #507).</summary>
internal sealed class SourcelessSting : RelicModel
{
    public override RelicRarity Rarity => RelicRarity.Common;

    public override async Task AfterCardPlayed(MegaCrit.Sts2.Core.GameActions.Multiplayer.PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        if (cardPlay.Card.Owner == Owner)
            await MegaCrit.Sts2.Core.Commands.CreatureCmd.Damage(choiceContext, Owner.Creature, 3m, MegaCrit.Sts2.Core.ValueProps.ValueProp.Unpowered, null, null);
    }
}
