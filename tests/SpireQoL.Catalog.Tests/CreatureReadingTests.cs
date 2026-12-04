using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Cards;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.Models.Powers;
using SpireQoL.Sim;
using Xunit;

namespace SpireQoL.Catalog.Tests;

/// <summary>
/// The creatures a hook's code names that the reader follows (decision #474), from real hook bodies on both branches: a card play's target
/// (cardPlay.Target), a potion's (BeforePotionUsed's target), every creature of a list passing a test (All over the hittable enemies) and the first
/// of a list (HittableEnemies[0]); and the adapter's read of a class's own enum (Surrounded's Facing).
/// </summary>
[Collection(GameFightCollection.Name)]
public class CreatureReadingTests
{
    public static TheoryData<string> Branches => new() { "beta", "main" };

    private static string PathOf(string branch) => branch == "main" ? BranchCode.MainPath : BranchCode.BetaPath;

    /// <summary>The creature facts of one hook's program of a class, read on a branch.</summary>
    private static List<HookFactValue> FactsOf(string branch, string className, HookName hook)
    {
        var code = BranchCode.Of(PathOf(branch));
        var type = code.Assembly.GetTypes().Single(candidate => candidate.Name == className);
        var reading = code.HookReading(type);
        Assert.True(reading.Whole, $"{className} on {branch}: {string.Join("; ", reading.Gaps)}");
        var program = reading.Spec.Hooks.Single(candidate => candidate.Hook == hook);
        return new ModelSpec(className, ModelKind.Power, new[] { program }).Values().OfType<HookFactValue>().ToList();
    }

    [Theory]
    [MemberData(nameof(Branches))]
    public void APlaysTargetIsTheCreatureItsCodeTests(string branch)
    {
        // SurroundedPower.BeforeCardPlayed: cardPlay.Target != null, then cardPlay.Target.HasPower<BackAttackLeftPower>() (its UpdateDirection).
        if (!File.Exists(PathOf(branch))) return;
        var facts = FactsOf(branch, nameof(SurroundedPower), HookName.BeforeCardPlayed);
        Assert.Contains(facts, fact => fact is { Fact: HookFact.CreatureThere, Creature.Who: HookWho.PlayTarget });
        Assert.Contains(facts, fact => fact is { Fact: HookFact.CreatureHasPower, Creature.Who: HookWho.PlayTarget, Of: nameof(BackAttackLeftPower) });
    }

    [Theory]
    [MemberData(nameof(Branches))]
    public void APotionsTargetIsTheCreatureItsCodeTests(string branch)
    {
        // SurroundedPower.BeforePotionUsed: target != null, then target.HasPower<BackAttackRightPower>().
        if (!File.Exists(PathOf(branch))) return;
        var facts = FactsOf(branch, nameof(SurroundedPower), HookName.BeforePotionUsed);
        Assert.Contains(facts, fact => fact is { Fact: HookFact.CreatureThere, Creature.Who: HookWho.PotionTarget });
        Assert.Contains(facts, fact => fact is { Fact: HookFact.CreatureHasPower, Creature.Who: HookWho.PotionTarget, Of: nameof(BackAttackRightPower) });
    }

    [Theory]
    [MemberData(nameof(Branches))]
    public void EveryHittableEnemyAndTheFirstOfThemAreRead(string branch)
    {
        // SurroundedPower.AfterDeath: All(HittableEnemies, e => e.HasPower<BackAttackLeftPower>()) as none failing it, and HittableEnemies[0] as the
        // first of them.
        if (!File.Exists(PathOf(branch))) return;
        var code = BranchCode.Of(PathOf(branch));
        var type = code.Assembly.GetTypes().Single(candidate => candidate.Name == nameof(SurroundedPower));
        var program = code.HookReading(type).Spec.Hooks.Single(candidate => candidate.Hook == HookName.AfterDeath);
        var values = new ModelSpec(type.Name, ModelKind.Power, new[] { program }).Values().ToList();
        Assert.Contains(values, value => value is HookCount { Over: HookItems.HittableEnemies, Where: not null });
        Assert.Contains(values, value => value is HookFactValue { Fact: HookFact.CreatureHasPower, Creature: { Who: HookWho.FirstListed, Listed: HookItems.HittableEnemies } });
    }

    [Fact]
    public void TheWayYouFaceIsReadAsItsOwnField()
    {
        // The adapter reads SurroundedPower's own Facing (an enum of its class) by its number, Left 1, as its code stores and compares it; a Strike
        // aimed at the Rocket behind you (BackAttackRightPower while you face left) turns you right.
        var fight = new GameFight();
        fight.Add<StrikeDefect>();
        var surrounded = (SurroundedPower)ModelDb.Power<SurroundedPower>().ToMutable();
        typeof(SurroundedPower).GetProperty(nameof(SurroundedPower.Facing))!.SetValue(surrounded, SurroundedPower.Direction.Left);
        surrounded.ApplyInternal(fight.Me.Creature, amount: 1m);
        var rocket = fight.Combat.CreateCreature(ModelDb.Monster<Seapunk>().ToMutable(), CombatSide.Enemy, slot: null);
        fight.Combat.AddCreature(rocket);
        ((BackAttackRightPower)ModelDb.Power<BackAttackRightPower>().ToMutable()).ApplyInternal(rocket, amount: 1m);
        var state = SimAdapter.Build(fight.Me, fight.Combat, out var ids);
        var facing = PowerId.Surrounded.Name + ".Facing";
        Assert.Equal(1, SimEngine.FieldsOf(state, Who.You)[facing]);
        var target = ids[rocket];
        var play = new SimPlay
        {
            Name = "StrikeDefect", TargetId = target, HandCard = 7, HandDelta = -1, IsAttack = true,
            Card = new SimCardPlay(new SimCard("StrikeDefect", SimCardType.Attack) { Energy = 1 }, Who.You, Target: target, PlayIndex: 0, PlayCount: 1, AutoPlay: false),
        };
        SimEngine.RunScriptTo(state, SimScript.Of(play), out var played, out _);
        Assert.Equal(0, SimEngine.FieldsOf(Assert.Single(played), Who.You)[facing]);
    }
}

/// <summary>
/// The powers on the pets the simulator keeps (TRACKER §22 "Pets, the rest"): it keeps no numbers of a pet's own (SimEngine.FieldsOf), so a board with
/// a power on a pet that keeps some is unknown (SimAdapter.PetPowerUnread). The pet powers the game gives keep none.
/// </summary>
public class PetPowerTests
{
    [Fact]
    public void APowerThatKeepsNumbersOfItsOwnIsUnknownOnAPet()
    {
        GameModels.EnsureLoaded();
        Assert.Null(SimAdapter.PetPowerUnread(ModelDb.Power<DieForYouPower>().ToMutable()));
        Assert.Null(SimAdapter.PetPowerUnread(ModelDb.Power<WuppysLoyaltyPower>().ToMutable()));
        Assert.Null(SimAdapter.PetPowerUnread(ModelDb.Power<StrengthPower>().ToMutable()));
        // Vigor keeps the attack it boosts (commandToModify); Impaled is kept in copies.
        Assert.Contains("on a pet keeps numbers of its own", SimAdapter.PetPowerUnread(ModelDb.Power<VigorPower>().ToMutable()));
        Assert.NotNull(SimAdapter.PetPowerUnread(ModelDb.Power<ImpaledPower>().ToMutable()));
    }
}
