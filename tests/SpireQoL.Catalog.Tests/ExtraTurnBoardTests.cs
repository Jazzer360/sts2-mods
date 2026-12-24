using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Powers;
using SpireQoL.Combat;
using SpireQoL.Sim;
using Sts2Mods.Core.Game;
using Xunit;

namespace SpireQoL.Catalog.Tests;

/// <summary>
/// An extra turn only some players take, read from the game's own fight (decision #927): CombatManager.PlayersTakingExtraTurn into SimState.ExtraTurnPlayers,
/// each player's own turn number, and the phase the turn is in, with two players and three.
/// </summary>
[Collection(GameFightCollection.Name)]
public class ExtraTurnBoardTests
{
    private static SimState Build(GameFight fight) => SimAdapter.Build(fight.Me, fight.Combat, out _);

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void TheBoardSaysWhoTakesTheTurn(int teammates)
    {
        var fight = new GameFight(teammates);
        using var inProgress = fight.InProgress();
        var (you, mate) = (fight.Me, fight.Teammates[0]);

        var everyones = Build(fight);
        Assert.Null(everyones.ExtraTurnPlayers);
        Assert.Null(everyones.TeammateTurnNumbers);

        // Yours: your number goes up, and theirs aren't yours any more.
        GameFight.ExtraTurnOf(you);
        var yours = Build(fight);
        Assert.Equal(new[] { Who.You }, yours.ExtraTurnPlayers);
        Assert.Equal(2, yours.TurnNumber);
        Assert.Equal(Enumerable.Repeat(1, teammates), yours.TeammateTurnNumbers);

        // Theirs next: the first teammate's as they take one (which brings them level with you).
        GameFight.ExtraTurnOf(mate);
        var theirs = Build(fight);
        Assert.Equal(new[] { Who.Teammate(0) }, theirs.ExtraTurnPlayers);
        Assert.Equal((2, 2), (theirs.TurnNumber, theirs.TurnNumberOf(Who.Teammate(0))));

        // An extra turn every player takes ends as any turn does.
        GameFight.ExtraTurnOf(fight.Teammates.Append(you).ToArray());
        Assert.Null(Build(fight).ExtraTurnPlayers);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void PlatingBlocksForThePlayersTakingTheTurnAlone(int teammates)
    {
        var fight = new GameFight(teammates);
        using var inProgress = fight.InProgress();
        var everyone = fight.Teammates.Prepend(fight.Me).ToList();
        foreach (var player in everyone)
        {
            player.PlayerCombatState!.IncrementTurnNumber(); // past the first turn
            ModelDb.Power<PlatingPower>().ToMutable().ApplyInternal(player.Creature, amount: 4);
        }
        int[] Gained()
        {
            var outcome = SimEngine.Run(Build(fight));
            return Enumerable.Range(0, teammates).Select(index => outcome.TeammateWorst(index).BlockGained).Prepend(outcome.Worst.BlockAtEnemyTurn).ToArray();
        }
        Assert.All(Gained(), block => Assert.Equal(4, block));
        foreach (var taking in everyone)
        {
            GameFight.ExtraTurnOf(taking);
            Assert.Equal(everyone.Select(player => player == taking ? 4 : 0), Gained());
        }
    }

    [Fact]
    public void AnExtraTurnChangesTheProbe()
    {
        // Between your turn's end and a teammate's extra turn nothing else may change: the forecast must not be last turn's.
        var fight = new GameFight(teammates: 1);
        using var inProgress = fight.InProgress();
        int Probe() => BoardProbe.Compute(fight.Me, fight.Combat);
        var before = Probe();
        GameFight.ExtraTurnOf(fight.Teammates[0]);
        var theirs = Probe();
        Assert.NotEqual(before, theirs);
        Assert.Equal(theirs, Probe());
    }

    [Fact]
    public void ATeammatesExtraTurnIsInTheirPhase()
    {
        // CombatManager.EndPlayerTurnPhaseOneInternal moves only the players ending the turn on to End; yours is Start all along. Between the end's two
        // phases (every player's ready waited for) that's all that says the turn's end has run.
        var fight = new GameFight(teammates: 2);
        using var inProgress = fight.InProgress();
        void Phase(Player player, PlayerTurnPhase phase) => typeof(PlayerCombatState).GetProperty(nameof(PlayerCombatState.Phase))!.SetValue(player.PlayerCombatState, phase);
        foreach (var player in fight.Teammates.Prepend(fight.Me)) Phase(player, PlayerTurnPhase.Start);
        GameFight.ExtraTurnOf(fight.Teammates[1]);
        Phase(fight.Teammates[1], PlayerTurnPhase.End);
        Assert.Equal(PlayerTurnPhase.End, Sts2State.PhaseOfTheTurn(fight.Me, fight.Combat));
        GameFight.ExtraTurnOf(fight.Me);
        Assert.Equal(PlayerTurnPhase.Start, Sts2State.PhaseOfTheTurn(fight.Me, fight.Combat));
    }
}
