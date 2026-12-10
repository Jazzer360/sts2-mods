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

/// <summary>
/// Keeps a tally in a field and in one of its own values (Tally's setter: _tally = value and DynamicVars["Tally"].BaseValue = value, as Wuppy's CurrentHp), set
/// to 3 as its owner plays a card: both stored, the same number (decision #751). Written for the tests, never in the game; read from its compiled code
/// (RuntimeCode.Read), never made.
/// </summary>
internal sealed class MirroredTally : RelicModel
{
    private int _tally;

    public override RelicRarity Rarity => RelicRarity.Common;

    protected override IEnumerable<MegaCrit.Sts2.Core.Localization.DynamicVars.DynamicVar> CanonicalVars =>
        new[] { new MegaCrit.Sts2.Core.Localization.DynamicVars.DynamicVar("Tally", 0m) };

    public int Tally
    {
        get => _tally;
        set
        {
            _tally = value;
            DynamicVars["Tally"].BaseValue = value;
        }
    }

    public override Task AfterCardPlayed(MegaCrit.Sts2.Core.GameActions.Multiplayer.PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        if (cardPlay.Card.Owner == Owner) Tally = 3;
        return Task.CompletedTask;
    }

    /// <summary>Flashes once its value is past 2: a hook that reads what the store keeps.</summary>
    public override Task BeforeCardPlayed(CardPlay cardPlay)
    {
        if (cardPlay.Card.Owner == Owner && DynamicVars["Tally"].IntValue > 2) Flash();
        return Task.CompletedTask;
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

/// <summary>
/// Toolbox's pick on a screen its owner can skip (decision #697): whether they take a card is their pick, so the hook stays a gap. Written for the tests, never in
/// the game; read from its compiled code (RuntimeCode.Read), never made. Its roll takes no random generator (null): only the code is read.
/// </summary>
internal sealed class SkippableToolbox : RelicModel
{
    public override RelicRarity Rarity => RelicRarity.Common;

    public override async Task BeforeHandDraw(MegaCrit.Sts2.Core.Entities.Players.Player player, MegaCrit.Sts2.Core.GameActions.Multiplayer.PlayerChoiceContext choiceContext, MegaCrit.Sts2.Core.Combat.ICombatState combatState)
    {
        if (player != Owner) return;
        var cards = MegaCrit.Sts2.Core.Factories.CardFactory.GetDistinctForCombat(Owner, ModelDb.CardPool<MegaCrit.Sts2.Core.Models.CardPools.ColorlessCardPool>().GetUnlockedCards(player.UnlockState, player.RunState.CardMultiplayerConstraint), 3, null!).ToList();
        var card = await MegaCrit.Sts2.Core.Commands.CardSelectCmd.FromChooseACardScreen(choiceContext, cards, Owner, canSkip: true);
        if (card != null) await MegaCrit.Sts2.Core.Commands.CardPileCmd.AddGeneratedCardToCombat(card, PileType.Hand, player);
    }
}

/// <summary>
/// The same pick, not skippable, among cards of its owner's hand, not a roll (decision #697): a card the pick takes from the hand isn't a roll's, so the hook stays a
/// gap. Written for the tests, never in the game; read from its compiled code (RuntimeCode.Read), never made.
/// </summary>
internal sealed class HandToolbox : RelicModel
{
    public override RelicRarity Rarity => RelicRarity.Common;

    public override async Task BeforeHandDraw(MegaCrit.Sts2.Core.Entities.Players.Player player, MegaCrit.Sts2.Core.GameActions.Multiplayer.PlayerChoiceContext choiceContext, MegaCrit.Sts2.Core.Combat.ICombatState combatState)
    {
        if (player != Owner) return;
        var cards = PileTypeExtensions.GetPile(PileType.Hand, Owner).Cards.Take(3).ToList();
        var card = await MegaCrit.Sts2.Core.Commands.CardSelectCmd.FromChooseACardScreen(choiceContext, cards, Owner);
        if (card != null) await MegaCrit.Sts2.Core.Commands.CardPileCmd.AddGeneratedCardToCombat(card, PileType.Hand, player);
    }
}

/// <summary>
/// Encore's count of the cards being played (decision #713) kept in two lists of its own data: BeforeCardPlayed adds the card played to both, ShouldPlay counts
/// one, AfterCardPlayed takes it from both. The simulator keeps a model's binds to a play as one (ReadModel.BoundKey, HookFact.BoundCount), so it's a gap
/// (decision #716). Written for the tests, never in the game; read from its compiled code (RuntimeCode.Read), never made.
/// </summary>
internal sealed class TwoListEncore : MegaCrit.Sts2.Core.Models.PowerModel
{
    private sealed class PlaysKept
    {
        public readonly List<CardModel> cardsBeingPlayed = new();
        public readonly List<CardModel> cardsSeen = new();
    }

    public override MegaCrit.Sts2.Core.Entities.Powers.PowerType Type => MegaCrit.Sts2.Core.Entities.Powers.PowerType.Debuff;

    public override MegaCrit.Sts2.Core.Entities.Powers.PowerStackType StackType => MegaCrit.Sts2.Core.Entities.Powers.PowerStackType.Counter;

    protected override object InitInternalData() => new PlaysKept();

    public override Task BeforeCardPlayed(CardPlay cardPlay)
    {
        if (cardPlay.Card.Owner.Creature != Owner) return Task.CompletedTask;
        GetInternalData<PlaysKept>().cardsBeingPlayed.Add(cardPlay.Card);
        GetInternalData<PlaysKept>().cardsSeen.Add(cardPlay.Card);
        return Task.CompletedTask;
    }

    public override bool ShouldPlay(CardModel card, MegaCrit.Sts2.Core.Entities.Cards.AutoPlayType autoPlayType) =>
        card.Owner.Creature != Owner || GetInternalData<PlaysKept>().cardsBeingPlayed.Count < Amount;

    public override Task AfterCardPlayed(MegaCrit.Sts2.Core.GameActions.Multiplayer.PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        if (cardPlay.Card.Owner.Creature != Owner) return Task.CompletedTask;
        GetInternalData<PlaysKept>().cardsSeen.Remove(cardPlay.Card);
        if (GetInternalData<PlaysKept>().cardsBeingPlayed.Remove(cardPlay.Card)) Flash();
        return Task.CompletedTask;
    }
}
