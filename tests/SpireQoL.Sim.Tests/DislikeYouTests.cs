using Xunit;
using static SpireQoL.Sim.Tests.ScriptBuilder;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// Dislike You (v0.115.0, beta only), read from its code (decision #765). DislikeYouPower.ModifyDamageMultiplicative raises a powered arrow attack's damage
/// on its owner by its amount in percent; BeforeAttack keeps the first powered arrow attack from a card (or no model) aimed at its owner alone
/// (command.SingleTarget, which the command's Targeting sets: AttackInfo.SingleTarget), and AfterAttack of that attack removes it. An attack at every enemy,
/// at random ones or an attack context's (AttackCommand.CreateContextAsync: aimed at every opponent, ValueProp.Move) has no single target.
/// </summary>
public class DislikeYouTests
{
    private const SimProps Arrow = SimProps.Move | SimProps.FromArrow;

    private static SimState Board(int dislike = 50)
    {
        var state = new SimState { Enemies = { Enemy(id: 0, hp: 100), Enemy(id: 1, hp: 100) } };
        state.You.Hp = 50;
        state.You.MaxHp = 80;
        state.Enemies[0].Powers = state.Enemies[0].Powers.With(PowerId.DislikeYou, amount: dislike);
        return state;
    }

    private static SimState After(SimState state, int target, AttackAction attack) =>
        Assert.Single(ScriptBuilder.After(state, Play(Card("Shot", SimCardType.Attack, SimCardTag.Shoot), target, plays: 1, attack)));

    [Fact]
    public void TheFirstPoweredArrowAttackAtItsOwnerAloneRemovesIt()
    {
        var after = After(Board(), target: 0, Attack(baseDamage: 10, props: Arrow));
        Assert.False(after.Enemies[0].Powers.Has(PowerId.DislikeYou));
        Assert.Equal(85, after.Enemies[0].Hp); // 10 raised by 50%
    }

    [Fact]
    public void EveryHitOfThatAttackIsRaisedBeforeTheRemoval()
    {
        // The removal is AfterAttack's: each hit of the attack it kept meets the power first.
        var after = After(Board(dislike: 75), target: 0, Attack(baseDamage: 8, hits: 3, props: Arrow));
        Assert.False(after.Enemies[0].Powers.Has(PowerId.DislikeYou));
        Assert.Equal(100 - 3 * 14, after.Enemies[0].Hp); // 8 raised by 75%: 14 each
    }

    [Fact]
    public void AnArrowAttackAtEveryEnemyIsRaisedButLeavesIt()
    {
        // TargetingAllOpponents: no single target, so BeforeAttack keeps nothing; its hit on the owner still meets the power.
        var after = After(Board(), target: Who.None, Attack(baseDamage: 10, mode: SimPlay.Target.All, props: Arrow));
        Assert.True(after.Enemies[0].Powers.Has(PowerId.DislikeYou));
        Assert.Equal(85, after.Enemies[0].Hp);
        Assert.Equal(90, after.Enemies[1].Hp);
    }

    [Fact]
    public void AnUnpoweredArrowAttackIsNeitherRaisedNorRemovesIt()
    {
        var after = After(Board(), target: 0, Attack(baseDamage: 10, props: Arrow | SimProps.Unpowered));
        Assert.True(after.Enemies[0].Powers.Has(PowerId.DislikeYou));
        Assert.Equal(90, after.Enemies[0].Hp);
    }

    [Fact]
    public void AnAttackThatIsNoArrowsLeavesIt()
    {
        var after = After(Board(), target: 0, Attack(baseDamage: 10));
        Assert.True(after.Enemies[0].Powers.Has(PowerId.DislikeYou));
        Assert.Equal(90, after.Enemies[0].Hp);
    }

    [Fact]
    public void AnArrowAttackAtAnotherEnemyLeavesIt()
    {
        var after = After(Board(), target: 1, Attack(baseDamage: 10, props: Arrow));
        Assert.True(after.Enemies[0].Powers.Has(PowerId.DislikeYou));
        Assert.Equal(90, after.Enemies[1].Hp);
    }

    [Fact]
    public void AnAttackContextsArrowHitAtItsOwnerLeavesIt()
    {
        // Rain Shot's hit is a CreatureCmd.Damage inside an attack context: the context's command is aimed at every opponent with ValueProp.Move, so
        // BeforeAttack keeps nothing (Rain Shot's own code removes the power after its hit). Its arrow damage is still raised.
        var after = After(Board(), target: 0, Attack(baseDamage: 10, props: Arrow) with { Command = SimAttackCommand.Context });
        Assert.True(after.Enemies[0].Powers.Has(PowerId.DislikeYou));
        Assert.Equal(85, after.Enemies[0].Hp);
    }

    [Fact]
    public void TheAttackIsToldItsSingleTarget()
    {
        // The read model asks AttackInfo.SingleTarget against its owner: an attack aimed at enemy 0 alone is kept, one with none isn't.
        var dislike = Assert.IsType<ReadModel>(SimModels.Get(PowerId.DislikeYou.Name));
        var state = Board();
        var card = Card("Shot");
        state.CurrentPlay = new SimCardPlay(card, Who.You, Target: 0, PlayIndex: 0, PlayCount: 1, AutoPlay: false);
        state.CurrentAttack = 1;
        var aimed = Assert.Single(dislike.BeforeAttack(state.Clone(), owner: 0, new AttackInfo(Id: 1, Who.You, Arrow, card) { SingleTarget = 0 }));
        Assert.Equal(1, aimed.Enemies[0].Fields[dislike.FieldKey("Data.commandToModify")]);
        var removed = Assert.Single(dislike.AfterAttack(aimed, owner: 0, new AttackInfo(Id: 1, Who.You, Arrow, card) { SingleTarget = 0 }));
        Assert.False(removed.Enemies[0].Powers.Has(PowerId.DislikeYou));
        var atAll = Assert.Single(dislike.BeforeAttack(state.Clone(), owner: 0, new AttackInfo(Id: 1, Who.You, Arrow, card)));
        Assert.Equal(0, atAll.Enemies[0].Fields[dislike.FieldKey("Data.commandToModify")]);
    }
}
