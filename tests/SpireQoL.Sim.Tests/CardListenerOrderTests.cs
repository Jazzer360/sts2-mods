using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// Card listeners in the game's order of their cards (decision #550): CombatState.IterateHookListeners tells each card of each pile in turn (hand, draw,
/// discard, exhaust, play), whatever its class. The engine follows that order where it can change an outcome: the hooks run for each copy wherever it is
/// (ModelSpec.FollowedByPile) are one pass over every class's copies (SimEngine.PileCopies). Every other card class's hook runs once for its class, at its
/// class's place, which is the game's outcome only where no other card's turn in the hook can change what it does: it acts on its own card's event alone
/// (`card == this`: one copy of all of them acts on an event) or does nothing the simulator follows (an UnknownStep, unknown where it acts). This scan
/// holds every card class read from the installed game's code (the catalog tests' read-models.json) to it.
/// </summary>
public class CardListenerOrderTests
{
    /// <summary>A hook's passes the game combines whatever their order (Hook.ShouldPlay: a card plays only where every listener says it may).</summary>
    private static readonly HashSet<HookName> CombinedInAnyOrder = new() { HookName.ShouldPlay };

    private static bool OnItsOwnCard(HookValue? value) =>
        ModelSpec.ValuesIn(value).Any(inside => inside is HookFactValue { Fact: HookFact.EventIsThisCard or HookFact.SourceIsThisCard });

    /// <summary>What one card class's program does that another card's turn in the same hook could change, or null: none.</summary>
    private static string? OrderDependent(HookProgram program)
    {
        if (ModelSpec.FollowedByPile(program) || CombinedInAnyOrder.Contains(program.Hook)) return null;
        foreach (var step in program.Steps)
            if (step is not UnknownStep && !OnItsOwnCard(step.When)) return $"its {step.GetType().Name} isn't held to its own card";
        if (program.Returns != null && !OnItsOwnCard(program.Returns)) return "its value isn't held to its own card";
        if (program.Modifies != null && !OnItsOwnCard(program.Modifies)) return "its change isn't held to its own card";
        return null;
    }

    [Fact]
    public void CardClassesSharingAHookRunInTheGamesOrderOrActOnlyOnTheirOwnCard()
    {
        var cards = ReadModelsFile.Specs().Where(spec => spec.Kind == ModelKind.Card).ToList();
        Assert.NotEmpty(cards);
        var failures = new List<string>();
        foreach (var shared in cards.SelectMany(spec => spec.Hooks.Select(program => (spec.Name, Program: program))).GroupBy(entry => entry.Program.Hook))
        {
            if (shared.Select(entry => entry.Name).Distinct().Count() < 2) continue;
            foreach (var (name, program) in shared)
                if (OrderDependent(program) is { } why)
                    failures.Add($"{name}.{program.Hook}: {why}, and other card classes answer {program.Hook} too: run it for each copy in the game's order of the cards (SimEngine.PileCopies), or show why their order can't change it");
        }
        Assert.True(failures.Count == 0, string.Join("\n", failures));
    }

    [Fact]
    public void TheScanFindsAClassActingOnSomethingSharedBesideAnother()
    {
        // A card class that would gain block on every play its owner makes, beside Banshee's Cry's own-cost change: the order of their cards would matter.
        var shared = new HookProgram(HookName.AfterCardPlayed, new HookStep[] { new GainBlockStep(new HookConstant(3m), new HookConstant(0m)) });
        Assert.NotNull(OrderDependent(shared));
        // Make It So's return runs for each copy in the game's order; a ShouldPlay is combined in any order.
        var makeItSo = ReadModelsFile.Specs().Single(spec => spec.Name == CardId.MakeItSo.Name).Hooks.Single();
        Assert.Null(OrderDependent(makeItSo));
        Assert.Null(OrderDependent(new HookProgram(HookName.ShouldPlay, Array.Empty<HookStep>()) { Returns = new HookConstant(1m) }));
    }
}
