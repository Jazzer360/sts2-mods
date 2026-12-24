using Xunit;
using static SpireQoL.Sim.Tests.ScriptBuilder;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// The board read inside an extra turn only some players take (decision #927; both branches): CombatManager.EndPlayerTurnPhaseOneInternal and
/// EndPlayerTurnPhaseTwoInternal end it for turnState.PlayersTakingExtraTurn alone (their auto-plays, the hooks' participants, their orbs, their cards in
/// hand, their flush), SwitchFromPlayerToEnemySide clears the list and asks every player for another, and the enemies then act on everyone.
/// </summary>
public class ExtraTurnPlayersTests
{
    private static SimState Board(int teammates, int hit = 0)
    {
        var state = new SimState { TurnNumber = 4, RoundNumber = 3, Enemies = { new SimEnemy { Id = 1, Name = "E1", Hp = 200, IntendsToAttack = hit > 0 } } };
        if (hit > 0) state.Enemies[0].Hits.Add(hit);
        state.You.Hp = state.You.MaxHp = 80;
        for (var i = 0; i < teammates; i++) state.Teammates.Add(new SimPlayer { Hp = 80, MaxHp = 80 });
        return state;
    }

    /// <summary>What a turn's end does for its owner, by case: the block of every player and the enemy's HP as the players' turn is over.</summary>
    private static (int[] Block, int[] EnemyHp) AtTurnEnd(string effect, int owner, int teammates, int[]? taking)
    {
        var state = Board(teammates);
        SimTeammateParityTests.Setup(effect, state, owner);
        state.ExtraTurnPlayers = taking;
        var outcome = SimEngine.Run(state);
        Assert.All(outcome.Branches, branch => Assert.Null(branch.Unmodelled));
        var block = new[] { outcome.Worst.BlockAtEnemyTurn }.Concat(Enumerable.Range(0, teammates).Select(index => outcome.TeammateWorst(index).BlockGained)).ToArray();
        return (block, outcome.Branches.Select(branch => branch.Enemy(id: 1)!.HpAtTurnEnd).Distinct().Order().ToArray());
    }

    [Theory]
    [MemberData(nameof(SimTeammateParityTests.Cases), MemberType = typeof(SimTeammateParityTests))]
    public void AnExtraTurnsEndIsItsPlayersAlone(string effect)
    {
        foreach (var teammates in new[] { 1, 2 })
        {
            var players = Enumerable.Range(0, teammates).Select(Who.Teammate).Prepend(Who.You).ToArray();
            foreach (var owner in players)
            {
                var everyones = AtTurnEnd(effect, owner, teammates, taking: null);
                Assert.True(everyones.Block.Any(block => block > 0) || everyones.EnemyHp.Any(hp => hp < 200), "the case does something as a turn ends");
                // Its owner's extra turn, with or without another player in it: as any turn of theirs.
                foreach (var taking in new[] { new[] { owner }, players })
                {
                    var theirs = AtTurnEnd(effect, owner, teammates, taking);
                    Assert.Equal(everyones.Block, theirs.Block);
                    Assert.Equal(everyones.EnemyHp, theirs.EnemyHp);
                }
                // One the owner doesn't take: nothing of theirs happens.
                var others = AtTurnEnd(effect, owner, teammates, taking: players.Where(player => player != owner).ToArray());
                Assert.All(others.Block, block => Assert.Equal(0, block));
                Assert.Equal(new[] { 200 }, others.EnemyHp);
            }
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void YourPlatingBlocksAgainInYourExtraTurnAndNotInATeammates(int teammates)
    {
        // The Incoming Damage board: 10 on everyone, 4 Plating on each player and 4 block from the turn before.
        int[] Lost(int[]? taking)
        {
            var state = Board(teammates, hit: 10);
            foreach (var player in state.PlayerIds)
            {
                var changed = state.MutablePlayer(player);
                (changed.Plating, changed.Block) = (4, 4);
            }
            state.ExtraTurnPlayers = taking;
            var branch = Assert.Single(SimEngine.Run(state).Branches);
            Assert.Null(branch.ExtraTurnPlayers); // over once its end has run: the enemies' turn is everyone's
            return branch.PlayerIds.Select(player => branch.Player(player)!.Taken).ToArray();
        }
        Assert.All(Lost(taking: null), lost => Assert.Equal(2, lost));
        Assert.Equal(new[] { 2 }.Concat(Enumerable.Repeat(6, teammates)), Lost(taking: new[] { Who.You }));
        Assert.Equal(new[] { 6, 2 }.Concat(Enumerable.Repeat(6, teammates - 1)), Lost(taking: new[] { Who.Teammate(0) }));
    }

    [Fact]
    public void YourHandDoesNothingAsATeammatesExtraTurnEnds()
    {
        // DoTurnEnd, the auto-plays and the flush run for the players ending the turn: a Burn kept in your hand (Runic Pyramid), an Ethereal card, your
        // Stampede and the cards themselves stay as they are.
        SimState Ended(int[]? taking)
        {
            var state = Board(teammates: 1);
            state.You.HandCount = 3;
            state.You.Fading = 1;
            state.You.TurnEndCards.Add(new TurnEndCard(CardId.Burn.Name, "Burn", Amount: 2) { Source = new SimCard(CardId.Burn.Name, SimCardType.Status) });
            state.You.Stampede = 1;
            var strike = new SimPlay { Name = "Strike", IsAttack = true, HitTarget = SimPlay.Target.Single, HandCard = 21, HandDelta = -1, TargetId = 1, Hits = 1, HitDamage = { [1] = 6 } };
            state.You.AutoHand = new() { new SimHandCard { Id = 21, Name = "Strike", IsAttack = true, Cost = 1, Plays = { strike } } };
            state.ExtraTurnPlayers = taking;
            return Assert.Single(SimEngine.Run(state).Branches);
        }
        var yours = Ended(taking: new[] { Who.You });
        Assert.Equal((2, 0, 194), (yours.You.Taken, yours.You.HandCount, yours.Enemy(id: 1)!.Hp));
        var theirs = Ended(taking: new[] { Who.Teammate(0) });
        Assert.Equal((0, 3, 200), (theirs.You.Taken, theirs.You.HandCount, theirs.Enemy(id: 1)!.Hp));
    }

    [Fact]
    public void AnotherExtraTurnIsAskedOfEveryPlayerAsItEnds()
    {
        // SwitchFromPlayerToEnemySide clears the list, then asks Hook.ShouldTakeExtraTurn of every player, the ones who sat it out too.
        var state = Board(teammates: 1);
        state.You.Powers = state.You.Powers.With(PowerId.ExtraTurn, amount: 1);
        state.ExtraTurnPlayers = new[] { Who.Teammate(0) };
        var outcome = SimEngine.Run(state);
        Assert.Equal(PowerId.ExtraTurn.Name, outcome.ExtraTurnFrom(Who.You));
        Assert.Null(outcome.ExtraTurnFrom(Who.Teammate(0)));
    }

    [Fact]
    public void ABonusOfYourTurnsEndIsNotAtStakeInATeammatesExtraTurn()
    {
        // Orichalcum pays as its owner's turn ends: a Block Potion drunk in a teammate's extra turn gives nothing up.
        bool Payable(int[] taking)
        {
            var state = Board(teammates: 1).WithRelic(Who.You, RelicId.Orichalcum, "Block", value: 6);
            state.ExtraTurnPlayers = taking;
            return !Assert.Single(SimEngine.Run(state).Branches).Payouts.Has(SimKeys.NoTurnEnd(Who.You));
        }
        Assert.True(Payable(taking: new[] { Who.You }));
        Assert.False(Payable(taking: new[] { Who.Teammate(0) }));
    }

    [Fact]
    public void YourPhaseStaysStartInATeammatesExtraTurn()
    {
        // StartTurn sets every player's phase to Start and moves only the ones taking the turn on to Play: Unceasing Top (IsValidPhase) doesn't draw for a
        // potion you use with your hand empty then, which the game lets you.
        bool Draws(int[]? taking)
        {
            var state = Board(teammates: 1);
            state.You.Potions = 1;
            state.You.Relics = state.You.Relics.With(RelicId.UnceasingTop, amount: 0);
            state.You.Draw = new SimDrawPile { Rest = { new SimDrawGroup(new SimDrawCard("plain"), Count: 3) } };
            state.ExtraTurnPlayers = taking;
            var potion = new SimPlay { Name = "BlockPotion", TargetId = Who.You, Potion = new SimPotionUse("BlockPotion", Who.You, Target: Who.You), Body = { Block(baseBlock: 12) } };
            return Assert.Single(SimEngine.Run(state, potion).Branches).Fired.Has(RelicId.UnceasingTop.Name);
        }
        Assert.True(Draws(taking: null));
        Assert.True(Draws(taking: new[] { Who.You }));
        Assert.False(Draws(taking: new[] { Who.Teammate(0) }));
    }

    [Fact]
    public void ATeammatesStoneCalendarCountsTheirOwnTurns()
    {
        // StoneCalendar: base.Owner.PlayerCombatState.TurnNumber == DamageTurn (7). Their extra turn raised their number and not yours (SwitchSides).
        int EnemyHp(int yourTurn, int[]? theirs)
        {
            var state = Board(teammates: 2).WithRelic(Who.Teammate(0), RelicId.StoneCalendar, "Damage", value: 9);
            (state.TurnNumber, state.TeammateTurnNumbers) = (yourTurn, theirs);
            return Assert.Single(SimEngine.Run(state).Branches).Enemy(id: 1)!.HpAtTurnEnd;
        }
        Assert.Equal(191, EnemyHp(yourTurn: 7, theirs: null));
        Assert.Equal(191, EnemyHp(yourTurn: 6, theirs: [7, 6]));
        Assert.Equal(200, EnemyHp(yourTurn: 7, theirs: [8, 7]));
        Assert.Equal(200, EnemyHp(yourTurn: 6, theirs: [6, 7]));
    }

    [Fact]
    public void AStateCarriesWhoTakesTheTurn()
    {
        var state = Board(teammates: 1);
        var everyones = state.FullKey();
        state.ExtraTurnPlayers = new[] { Who.Teammate(0) };
        var theirs = state.FullKey();
        Assert.NotEqual(everyones, theirs);
        state.TeammateTurnNumbers = new[] { 5 };
        Assert.NotEqual(theirs, state.FullKey());
        var read = SimState.FromJson(state.ToJson());
        Assert.Equal(new[] { Who.Teammate(0) }, read.ExtraTurnPlayers);
        Assert.Equal(new[] { 5 }, read.TeammateTurnNumbers);
    }
}
