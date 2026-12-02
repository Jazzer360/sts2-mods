using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// Phantom Blades read from its code (decision #492): ModifyDamageAdditive's amount on its owner's powered Shiv hits while no Shiv play of theirs finished
/// this turn (the damage's card's tag, HookFact.SourceCardTag, and the fight's log's Shiv plays this turn), and its Retain on its owner's Shivs (beta's
/// keyword pass), which no simulation asks: the turn's end asks a pass for Ethereal only.
/// </summary>
public class SimPhantomBladesTests
{
    private static SimState Board()
    {
        var state = new SimState { TurnNumber = 2 };
        state.Enemies.Add(new SimEnemy { Id = 0, Name = "E0", Hp = 100, Hits = new List<int> { 5 } });
        state.You.Hp = 50;
        state.You.MaxHp = 60;
        state.Teammates.Add(new SimPlayer { Hp = 40, MaxHp = 60 });
        state.You.Powers = state.You.Powers.With(PowerId.PhantomBlades, amount: 3);
        return state;
    }

    private static SimCardPlay Played(int owner, params SimCardTag[] tags) =>
        new(new SimCard("Shiv", SimCardType.Attack) { Tags = tags.ToHashSet() }, owner, Target: 0, PlayIndex: 0, PlayCount: 1, AutoPlay: false);

    private static int Hit(SimState state, SimCardPlay play, int dealer) => SimEngine.CalcDamage(state, 4, new DamageCtx(dealer, Target: 0, SimProps.Move, play.Card, play));

    [Fact]
    public void ItsFirstShivEachTurnDealsItsAmountMore()
    {
        var state = Board();
        Assert.IsType<ReadModel>(SimModels.Get(PowerId.PhantomBlades.Name));
        Assert.Equal(7, Hit(state, Played(Who.You, SimCardTag.Shiv), Who.You));
        // Not a Strike, not a teammate's Shiv.
        Assert.Equal(4, Hit(state, Played(Who.You, SimCardTag.Strike), Who.You));
        Assert.Equal(4, Hit(state, Played(Who.Teammate(teammateIndex: 0), SimCardTag.Shiv), Who.Teammate(teammateIndex: 0)));
        // Once a Shiv play of yours finished this turn, no more.
        var player = state.MutablePlayer(Who.You);
        player.Turn = SimKeys.CountPlay(player.Turn, PlayStage.Finished, SimCardType.Attack, new HashSet<SimCardTag> { SimCardTag.Shiv });
        Assert.Equal(4, Hit(state, Played(Who.You, SimCardTag.Shiv), Who.You));
    }

    [Fact]
    public void ItsRetainIsNoEtherealTheTurnsEndAsks()
    {
        var state = Board();
        var shiv = new SimCard("Shiv", SimCardType.Attack) { Tags = new() { SimCardTag.Shiv } };
        var model = SimModels.Get(PowerId.PhantomBlades.Name)!;
        Assert.Equal(SimKeyword.Retain, model.TryModifyKeywordsInCombat(state, Who.You, new SimCostedCard(shiv, Who.You, SimCardPile.Hand)));
        Assert.Equal(SimKeyword.None, model.TryModifyKeywordsInCombat(state, Who.You, new SimCostedCard(shiv with { Tags = new() { SimCardTag.Strike } }, Who.You, SimCardPile.Hand)));
        Assert.Equal(SimKeyword.None, model.TryModifyKeywordsInCombat(state, Who.You, new SimCostedCard(shiv, Who.Teammate(teammateIndex: 0), SimCardPile.Hand)));
        Assert.False(SimEngine.KeywordAdded(state, Who.You, shiv, SimKeyword.Ethereal));
    }
}
