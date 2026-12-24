using System.Reflection;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Monsters;
using SpireQoL.Procs.Programs;
using SpireQoL.Sim;
using Xunit;

namespace SpireQoL.Catalog.Tests;

/// <summary>
/// The cards whose code makes an attack context (AttackCommand.CreateContextAsync, decision #890): one a play, its hooks around everything given to it.
/// Several damages of one play sharing it are one attack (SimAttackCommand.SharedContext: Timber's), so a new card's are read as such, not by its name.
/// </summary>
[Collection(GameFightCollection.Name)]
public class AttackContextScanTests
{
    private const BindingFlags Own = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

    /// <summary>The calls that make a context in a class's own code (its methods, its async bodies and its lambdas).</summary>
    private static int MadeIn(Type type) =>
        type.GetMethods(Own).Where(method => method.GetMethodBody() != null).SelectMany(method => RuntimeCode.Read(method)).Count(code => code.Member is { Name: "CreateContextAsync" })
        + type.GetNestedTypes(Own).Sum(MadeIn);

    [Fact]
    public void EveryCardThatMakesAContextMakesOneAndItsDamagesShareIt()
    {
        Assert.True(GameModels.EnsureLoaded() > 500, "the game's cards didn't load");
        var making = 0;
        var sharing = new List<string>();
        foreach (var canonical in ModelDb.AllCards)
        {
            var program = CardPrograms.Of(canonical.GetType());
            var made = MadeIn(canonical.GetType());
            var given = program.All().OfType<OtherCallStep>().Count(call => call.Name == "AttackContext.AddHit");
            Assert.True(given == 0 || made == 1, $"{canonical.GetType().Name} makes {made} attack contexts and gives {given} hits: SimAdapter.InOneContext reads one");
            if (made == 0) continue;
            making++;
            var fight = new GameFight();
            var enemy = fight.Combat.CreateCreature(ModelDb.Monster<Axebot>().ToMutable(), CombatSide.Enemy, slot: null);
            fight.Combat.AddCreature(enemy);
            var card = fight.Combat.CreateCard(canonical, fight.Me);
            PileType.Hand.GetPile(fight.Me).AddInternal(card);
            SimAdapter.Build(fight.Me, fight.Combat, out var ids);
            var body = SimAdapter.Play(card, fight.Me, fight.Combat, ids, targetId: ids[enemy]).Body;
            var damages = SimEngine.Flattened(body).OfType<AttackAction>().ToList();
            Assert.NotEmpty(damages);
            var shared = damages.Count(attack => attack.Command == SimAttackCommand.SharedContext);
            Assert.Equal(damages.Count(attack => attack.Command == SimAttackCommand.Context), shared > 0 ? 0 : 1);
            Assert.Equal(shared > 0 ? 1 : 0, body.Count(action => action is BeginAttackContextAction));
            Assert.Equal(shared > 0 ? 1 : 0, body.Count(action => action is EndAttackContextAction));
            if (shared == 0) continue;
            sharing.Add(canonical.GetType().Name);
            // Made before the first of them, ended after the last, both on every way the play goes.
            static bool Holds(SimAction action) => SimEngine.Flattened(new[] { action }).Any(inner => inner is AttackAction { Command: SimAttackCommand.SharedContext });
            Assert.True(body.FindIndex(action => action is BeginAttackContextAction) < body.FindIndex(Holds));
            Assert.True(body.FindIndex(action => action is EndAttackContextAction) > body.FindLastIndex(Holds));
        }
        Assert.True(making >= 2, "no card makes an attack context: is the name still the game's?");
        Assert.True(making > sharing.Count, "a card with one damage in its context keeps its own");
    }
}
