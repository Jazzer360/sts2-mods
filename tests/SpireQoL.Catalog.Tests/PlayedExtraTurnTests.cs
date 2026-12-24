using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Potions;
using MegaCrit.Sts2.Core.Models.Powers;
using Xunit;
using static SpireQoL.Catalog.Tests.PlayedBoard;

namespace SpireQoL.Catalog.Tests;

/// <summary>
/// An extra turn only some players take (decision #927), played by the game's own code (PlayedBoard, decision #919): Ambergris thrown at a player and the turn
/// ended, so the game has started theirs; then a power or relic on a board in it, and its end and the enemies' turn after, held to the simulator's outcomes.
/// </summary>
[Collection(GameFightCollection.Name)]
public class PlayedExtraTurnTests
{
    private static Part ExtraTurnOf(string who) => new($"{who}'s extra turn", fight =>
    {
        var ambergris = ModelDb.Potion<Ambergris>().ToMutable();
        fight.Me.AddPotionInternal(ambergris);
        PlayedFight.Use(ambergris, Creature(fight, who));
        PlayedFight.EndTurn();
        // The one turn: not another after it.
        Assert.All(fight.Combat.Players, player => Assert.Equal(player.Creature == Creature(fight, who), MegaCrit.Sts2.Core.Combat.CombatManager.Instance.IsPartOfPlayerTurn(player)));
    });

    [Theory]
    [InlineData("me", 1)]
    [InlineData("mate", 1)]
    [InlineData("me", 2)]
    [InlineData("mate", 2)]
    public void ItsEndIsWhatTheSimulatorSays(string who, int teammates)
    {
        GameModels.EnsureLoaded();
        var wrong = new List<string>();
        var (right, unknown) = (0, 0);
        void Check(params Part[] parts)
        {
            var (verdict, detail) = Try(teammates, [ExtraTurnOf(who), .. parts], Nothing);
            if (verdict == Verdict.Wrong) wrong.Add($"{string.Join(" + ", parts.Select(part => part.Name))} {detail}");
            else if (verdict == Verdict.Right) right++;
            else unknown++;
        }
        Check();
        foreach (var holder in new[] { "me", "mate" })
        {
            // Not Sandpit put on by itself: in a fight The Insatiable's is aimed at a player (its Target), which its count waits on (PlayedTurnTests).
            foreach (var power in Real(ModelDb.AllPowers).Where(power => power is not SandpitPower)) Check(Power(power, holder));
            foreach (var relic in Real(ModelDb.AllRelics)) Check(Relic(relic, holder));
        }
        Assert.True(wrong.Count == 0, $"the game did something else on {wrong.Count} boards ({right} right, {unknown} unknown):\n{string.Join("\n", wrong.Take(25))}");
        Assert.True(right > unknown * 5, $"{right} right, {unknown} unknown");
    }
}
