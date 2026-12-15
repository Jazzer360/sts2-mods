using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Powers;
using SpireQoL.Procs.Programs;
using Xunit;

namespace SpireQoL.Catalog.Tests;

/// <summary>
/// A play's CardPlay is read as the game's, whatever the method names it (decision #862; by the names of the method it overrides since #863: OverrideParameterNameTests): another mod's card whose OnPlay names it `play` (`play.Target`)
/// applies its power to the play's target, as a game card's `cardPlay.Target` does, where its play was unknown ("applies PoisonPower to a creature its
/// translation doesn't name (play.Target)"). Every game class names it `cardPlay`, so the game's cards read as they did.
/// </summary>
public class PlayParameterNameTests
{
    /// <summary>Written for the tests, never in the game: a card of another mod whose OnPlay names its CardPlay `play`.</summary>
    private sealed class RenamedPlayPoison : CardModel
    {
        public override int MaxUpgradeLevel => 0;

        public RenamedPlayPoison()
            : base(1, CardType.Skill, CardRarity.Common, TargetType.AnyEnemy)
        {
        }

        protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay play)
        {
            ArgumentNullException.ThrowIfNull(play.Target, "play.Target");
            await PowerCmd.Apply<PoisonPower>(choiceContext, play.Target, 3m, Owner.Creature, this);
        }
    }

    /// <summary>The same card with the game's name for it.</summary>
    private sealed class NamedPlayPoison : CardModel
    {
        public override int MaxUpgradeLevel => 0;

        public NamedPlayPoison()
            : base(1, CardType.Skill, CardRarity.Common, TargetType.AnyEnemy)
        {
        }

        protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
        {
            ArgumentNullException.ThrowIfNull(cardPlay.Target, "cardPlay.Target");
            await PowerCmd.Apply<PoisonPower>(choiceContext, cardPlay.Target, 3m, Owner.Creature, this);
        }
    }

    private static ProgramValue? WhomOf(Type card)
    {
        var apply = Assert.Single(CardPrograms.Of(card).All().OfType<CommandStep>(), step => step.Command is { Name: "Apply", DeclaringType: "PowerCmd" });
        return StepValues.ValueAt(apply, 1);
    }

    [Fact]
    public void APlayNamedAnyOtherWayIsStillThePlaysTarget()
    {
        Assert.True(StepValues.IsTarget(WhomOf(typeof(NamedPlayPoison))));
        Assert.True(StepValues.IsTarget(WhomOf(typeof(RenamedPlayPoison))));
        Assert.Equal(WhomOf(typeof(NamedPlayPoison))!.ToString(), WhomOf(typeof(RenamedPlayPoison))!.ToString());
    }
}
