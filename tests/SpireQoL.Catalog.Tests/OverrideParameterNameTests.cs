using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Powers;
using SpireQoL.Procs.Programs;
using SpireQoL.Sim;
using Xunit;

namespace SpireQoL.Catalog.Tests;

/// <summary>
/// An override of a game method is read by the parameter names of the method it overrides (decision #863, after #862's CardPlay by its type): another
/// mod's card or power may name a hook's parameters as it likes (`play`, `victim`, `attacker`, `given`), in an async body, a plain one or a lambda that
/// captures one, and reads as the same code with the game's names (`cardPlay`, `target`, `dealer`, `amount`) does. Each pair below is the same code
/// twice, written for the tests and never in the game: once with the game's names, once renamed.
/// </summary>
public class OverrideParameterNameTests
{
    /// <summary>A card whose OnPlay isn't async (it returns the command's task), naming its CardPlay `play`.</summary>
    private sealed class PlainRenamedPoison : CardModel
    {
        public override int MaxUpgradeLevel => 0;

        public PlainRenamedPoison()
            : base(1, CardType.Skill, CardRarity.Common, TargetType.AnyEnemy)
        {
        }

        protected override Task OnPlay(PlayerChoiceContext choiceContext, CardPlay play) =>
            PowerCmd.Apply<PoisonPower>(choiceContext, play.Target!, 3m, Owner.Creature, this);
    }

    /// <summary>The same card with the game's name for it.</summary>
    private sealed class PlainNamedPoison : CardModel
    {
        public override int MaxUpgradeLevel => 0;

        public PlainNamedPoison()
            : base(1, CardType.Skill, CardRarity.Common, TargetType.AnyEnemy)
        {
        }

        protected override Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay) =>
            PowerCmd.Apply<PoisonPower>(choiceContext, cardPlay.Target!, 3m, Owner.Creature, this);
    }

    /// <summary>A card whose lambda captures its renamed CardPlay: poison on every enemy but the play's target.</summary>
    private sealed class CapturedRenamedPoison : CardModel
    {
        public override int MaxUpgradeLevel => 0;

        public CapturedRenamedPoison()
            : base(1, CardType.Skill, CardRarity.Common, TargetType.AnyEnemy)
        {
        }

        protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay play)
        {
            await PowerCmd.Apply<PoisonPower>(choiceContext, CombatState!.HittableEnemies.Where(enemy => enemy != play.Target), 3m, Owner.Creature, this);
        }
    }

    /// <summary>The same card with the game's name for it.</summary>
    private sealed class CapturedNamedPoison : CardModel
    {
        public override int MaxUpgradeLevel => 0;

        public CapturedNamedPoison()
            : base(1, CardType.Skill, CardRarity.Common, TargetType.AnyEnemy)
        {
        }

        protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
        {
            await PowerCmd.Apply<PoisonPower>(choiceContext, CombatState!.HittableEnemies.Where(enemy => enemy != cardPlay.Target), 3m, Owner.Creature, this);
        }
    }

    private static string ApplyTargetsOf(Type card)
    {
        var apply = Assert.Single(CardPrograms.Of(card).All().OfType<CommandStep>(), step => step.Command is { Name: "Apply", DeclaringType: "PowerCmd" });
        return StepValues.ValueAt(apply, 1)!.ToString();
    }

    [Fact]
    public void APlainOnPlaysRenamedPlayIsThePlaysTarget()
    {
        var renamed = CardPrograms.Of(typeof(PlainRenamedPoison)).All().OfType<CommandStep>().Single(step => step.Command is { Name: "Apply", DeclaringType: "PowerCmd" });
        Assert.True(StepValues.IsTarget(StepValues.ValueAt(renamed, 1)));
        Assert.Equal(ApplyTargetsOf(typeof(PlainNamedPoison)), ApplyTargetsOf(typeof(PlainRenamedPoison)));
    }

    [Fact]
    public void ALambdasCaptureOfARenamedPlayIsThePlay()
    {
        Assert.Contains("cardPlay", ApplyTargetsOf(typeof(CapturedNamedPoison)), StringComparison.Ordinal);
        Assert.Equal(ApplyTargetsOf(typeof(CapturedNamedPoison)), ApplyTargetsOf(typeof(CapturedRenamedPoison)));
    }

    /// <summary>The model read from a class's hooks, as the simulator's tests load it (read-models.json's writing), and whether it read whole.</summary>
    private static (string Spec, bool Whole, string Gaps) Reading(Type type)
    {
        var reading = HookReader.Read(type, RuntimeCode.Read);
        return (HookProgramJson.Write(new[] { reading.Spec }), reading.Whole, string.Join("; ", reading.Gaps));
    }

    public static TheoryData<string> Models => new() { "Barrier", "Edge", "Ward", "Tally" };

    [Theory]
    [MemberData(nameof(Models))]
    public void AHookReadsTheSameWhateverItsParametersAreNamed(string model)
    {
        var named = Reading(typeof(MegaCrit.TestRenamed.Named.Barrier).Assembly.GetType("MegaCrit.TestRenamed.Named." + model)!);
        var renamed = Reading(typeof(MegaCrit.TestRenamed.Named.Barrier).Assembly.GetType("MegaCrit.TestRenamed.Renamed." + model)!);
        Assert.True(named.Whole, named.Gaps);
        Assert.Equal(named, renamed);
    }
}
