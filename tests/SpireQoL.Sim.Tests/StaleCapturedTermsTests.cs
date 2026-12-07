using Xunit;
using static SpireQoL.Sim.Tests.ScriptBuilder;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// Three damage terms that were captured at the play's start (decision #650 read them only to a gap) are read whole from their code (decision #653), so
/// each is asked on every hit with the board as it is then:
/// - UndyingSigil.ModifyDamageMultiplicative: a powered attack on its owner by another creature whose CurrentHp is at most its DoomPower amount is
///   halved (DamageDecrease 0.5). A play that brings an enemy to its Doom halves its attack that turn.
/// - OneForAllPower.ModifyDamageAdditive: its owner's own powered attack from a card that doesn't cost X gains Amount when its play spent no energy
///   (Resources.EnergySpent 0 for a play from hand; EnergyValue 0 for an auto-play).
/// - MiniatureCannon.ModifyDamageAdditive: its owner's powered attack from an upgraded card gains ExtraDamage 3, the card as it is at the hit.
/// </summary>
public class StaleCapturedTermsTests
{
    private static SimEnemy Attacker(int id, int hp, int hit) =>
        new() { Id = id, Name = $"E{id}", Hp = hp, Hits = new() { hit }, Intent = new List<IntentHit> { new(Base: hit) }, IntendsToAttack = true };

    private static SimState Fight(params SimEnemy[] enemies)
    {
        var state = new SimState();
        state.You.Hp = 60;
        state.You.MaxHp = 80;
        state.Enemies.AddRange(enemies);
        return state;
    }

    private static SimState Only(SimOutcome outcome) => Assert.Single(outcome.Branches);

    private static SimScript Strike(int damage, SimCard? card = null, bool autoPlay = false) => new()
    {
        Name = "Strike",
        Actions = { new CardPlayAction(new SimCardPlay(card ?? Card("Strike"), Who.You, Target: 0, PlayIndex: 0, PlayCount: 1, autoPlay), new SimAction[] { Attack(damage) }) },
    };

    [Fact]
    public void UndyingSigilHalvesTheAttackOfAnEnemyThePlayBringsToItsDoom()
    {
        // 30 HP under 10 Doom attacks for 20 at full. A 20-damage Strike takes it to 10, at its Doom: its 20 is halved to 10 (and Doom kills it at its
        // side's turn end, after it attacks). A 19-damage Strike leaves it at 11, over its Doom: the full 20.
        SimState Board()
        {
            var enemy = Attacker(id: 0, hp: 30, hit: 20);
            enemy.Powers = enemy.Powers.With(PowerId.Doom, amount: 10);
            var state = WithBystander(Fight(enemy));
            state.You.Relics = state.You.Relics.With(RelicId.UndyingSigil, 0);
            return state;
        }

        Assert.Equal(20, Only(SimEngine.Run(Board())).Taken);
        var atItsDoom = Only(SimEngine.Run(Board(), Strike(damage: 20)));
        Assert.Equal(10, atItsDoom.Taken);
        Assert.False(atItsDoom.Enemy(id: 0)!.Alive);
        Assert.Null(atItsDoom.Unmodelled);
        Assert.Equal(20, Only(SimEngine.Run(Board(), Strike(damage: 19))).Taken);
    }

    [Fact]
    public void UndyingSigilHalvesTheAttackOfAnEnemyThePlayDooms()
    {
        // 30 HP, no Doom: the full 20. A play giving it 30 Doom brings it to its Doom: halved.
        SimState Board()
        {
            var state = WithBystander(Fight(Attacker(id: 0, hp: 30, hit: 20)));
            state.You.Relics = state.You.Relics.With(RelicId.UndyingSigil, 0);
            return state;
        }

        var doom = new SimScript
        {
            Name = "Doom",
            Actions =
            {
                new CardPlayAction(new SimCardPlay(Card("Doom", SimCardType.Skill), Who.You, Target: 0, PlayIndex: 0, PlayCount: 1, AutoPlay: false),
                    new SimAction[] { new ApplyPowerAction(PowerId.Doom, Amount: 30) { To = ApplyPowerAction.Where.Target, Debuff = true } }),
            },
        };
        Assert.Equal(20, Only(SimEngine.Run(Board())).Taken);
        Assert.Equal(10, Only(SimEngine.Run(Board(), doom)).Taken);
    }

    [Fact]
    public void OneForAllAddsToAnAttackWhosePlaySpentNoEnergy()
    {
        static SimState Board()
        {
            var state = WithBystander(Fight(Enemy(id: 0, hp: 50)));
            state.You.Powers = state.You.Powers.With(PowerId.OneForAll, amount: 4);
            return state;
        }

        int Dealt(SimCard card, bool autoPlay = false) => 50 - Only(SimEngine.Run(Board(), Strike(damage: 6, card, autoPlay))).Enemy(id: 0)!.Hp;

        // From hand: free (0 spent) gains 4; 1 spent gains nothing; X never does, even for 0.
        Assert.Equal(10, Dealt(Card("Strike") with { Energy = 0 }));
        Assert.Equal(6, Dealt(Card("Strike") with { Energy = 1 }));
        Assert.Equal(6, Dealt(Card("Whirlwind") with { CostsX = true }));
        // An auto-play spends nothing; it gains 4 when the card's energy value is 0, nothing when it's 1.
        Assert.Equal(10, Dealt(Card("Strike") with { Energy = 0 }, autoPlay: true));
        Assert.Equal(6, Dealt(Card("Strike") with { Energy = 1 }, autoPlay: true));
    }

    [Fact]
    public void OneForAllGainedInThePlayCountsForTheNextAttack()
    {
        // The power applied mid-play is asked on the hit after it: nothing captured at the play's start (when you had none) holds it back.
        var state = WithBystander(Fight(Enemy(id: 0, hp: 50)));
        var script = new SimScript
        {
            Name = "OneForAll",
            Actions =
            {
                new CardPlayAction(new SimCardPlay(Card("OneForAll") with { Energy = 0 }, Who.You, Target: 0, PlayIndex: 0, PlayCount: 1, AutoPlay: false),
                    new SimAction[] { new ApplyPowerAction(PowerId.OneForAll, Amount: 4) { To = ApplyPowerAction.Where.You }, Attack(baseDamage: 6) }),
            },
        };
        Assert.Equal(40, Only(SimEngine.Run(state, script)).Enemy(id: 0)!.Hp);
    }

    [Fact]
    public void MiniatureCannonAddsToAnUpgradedCardsAttack()
    {
        static SimState Board()
        {
            var state = WithBystander(Fight(Enemy(id: 0, hp: 50)));
            state.You.Relics = state.You.Relics.With(RelicId.MiniatureCannon, 0);
            return state;
        }

        Assert.Equal(41, Only(SimEngine.Run(Board(), Strike(damage: 6, Card("Strike") with { Upgraded = true }))).Enemy(id: 0)!.Hp);
        Assert.Equal(44, Only(SimEngine.Run(Board(), Strike(damage: 6))).Enemy(id: 0)!.Hp);
    }
}
