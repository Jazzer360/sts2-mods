using Xunit;
using static SpireQoL.Sim.Tests.ScriptBuilder;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// Wah Hammer's ModifyDamageMultiplicative read from its code as a card listener (decision #537): 2 where cardSource == this and the target has Impaled,
/// else 1 (WahHammer.ModifyDamageMultiplicative, beta and main alike), asked per hit in the damage pipeline from its owner's piles. It replaced its
/// doubling captured on the board as its play started, which a replay kept after the first hit knocked the target's last arrow out.
/// </summary>
public class WahHammerTests
{
    private static SimCard WahHammer() => Card(CardId.WahHammer.Name, SimCardType.Attack, SimCardTag.Wah);

    private static SimState Board(bool impaled, int hitCounter = 3)
    {
        var state = new SimState { Enemies = { Enemy(id: 0, hp: 100), Bystander(id: 1) } };
        state.You.Cards = state.You.Cards.With(CardId.WahHammer, amount: 1);
        if (impaled) Impale(state, enemyId: 0, applier: Who.You, arrows: 1, hitCounter: hitCounter);
        return state;
    }

    [Fact]
    public void ItsOwnHitIsDoubledOnAnImpaledTargetOnly()
    {
        Assert.Equal(82, Assert.Single(After(Board(impaled: true), Play(WahHammer(), target: 0, plays: 1, Attack(baseDamage: 9)))).Enemy(id: 0)!.Hp);
        Assert.Equal(91, Assert.Single(After(Board(impaled: false), Play(WahHammer(), target: 0, plays: 1, Attack(baseDamage: 9)))).Enemy(id: 0)!.Hp);
    }

    [Fact]
    public void AnotherCardsHitIsntDoubled()
    {
        // Wah Hammer in your piles answers only for its own damage (cardSource != this: 1).
        Assert.Equal(94, Assert.Single(After(Board(impaled: true), Play(Card("Strike"), target: 0, plays: 1, Attack(baseDamage: 6)))).Enemy(id: 0)!.Hp);
    }

    [Fact]
    public void AReplayAfterTheLastArrowCameOutIsntDoubled()
    {
        // Played twice at an enemy holding your last arrow, its counter at 1: the first hit (18) knocks the arrow out and Impaled with it
        // (ImpaledPower.AfterDamageReceived), so the replay's hit is 9. The doubling captured on the board gave 18 twice.
        var after = Assert.Single(After(Board(impaled: true, hitCounter: 1), Play(WahHammer(), target: 0, plays: 2, Attack(baseDamage: 9))));
        Assert.Equal(73, after.Enemy(id: 0)!.Hp);
        Assert.False(SimEngine.IsImpaled(after, enemy: 0));
    }

    [Fact]
    public void EachPlayersCopyAnswersForTheirOwnCardsOnly()
    {
        // A teammate's Wah Hammer in their piles too: your Wah Hammer's hit is doubled once (yours), not twice; theirs likewise by their own.
        var state = Board(impaled: true);
        state.Teammates.Add(new SimPlayer { Hp = 40, MaxHp = 60, Cards = CardSet.Empty.With(CardId.WahHammer, amount: 1) });
        Assert.Equal(82, Assert.Single(After(state, Play(WahHammer(), target: 0, plays: 1, Attack(baseDamage: 9)))).Enemy(id: 0)!.Hp);
        var theirs = new SimScript
        {
            Name = "theirs",
            Actions = { new CardPlayAction(new SimCardPlay(WahHammer(), Who.Teammate(teammateIndex: 0), 0, PlayIndex: 0, PlayCount: 1, AutoPlay: false), new SimAction[] { Attack(baseDamage: 9) }) },
        };
        Assert.Equal(82, Assert.Single(After(state, theirs)).Enemy(id: 0)!.Hp);
        // Without one in their piles, their Wah Hammer isn't yours to double (its card play their own).
        var yoursOnly = Board(impaled: true);
        yoursOnly.Teammates.Add(new SimPlayer { Hp = 40, MaxHp = 60 });
        Assert.Equal(91, Assert.Single(After(yoursOnly, theirs)).Enemy(id: 0)!.Hp);
    }

    [Fact]
    public void ACardMadeAtRandomIsUnknown()
    {
        // A card whose class only a roll knows (Calamity's): whether it's a Wah Hammer isn't followed.
        var random = Card("Random", SimCardType.Attack) with { RandomClass = true };
        var after = Assert.Single(After(Board(impaled: true), Play(random, target: 0, plays: 1, Attack(baseDamage: 9))));
        Assert.Contains(CardId.WahHammer.Name, after.Unmodelled ?? "", StringComparison.Ordinal);
    }

    [Fact]
    public void ACardMadeAtRandomAtATargetWithoutImpaledIsPredicted()
    {
        // Decision #538: its code asks cardSource != this first, but every guard returns 1, so at a target without Impaled its answer is 1 whatever the
        // card is: no unknown, the hit as dealt. Likewise a card known only by what a pick took.
        var random = Card("Random", SimCardType.Attack) with { RandomClass = true };
        var after = Assert.Single(After(Board(impaled: false), Play(random, target: 0, plays: 1, Attack(baseDamage: 9))));
        Assert.Null(after.Unmodelled);
        Assert.Equal(91, after.Enemy(id: 0)!.Hp);
        var picked = Card("Picked", SimCardType.Attack) with { Picked = true };
        var afterPicked = Assert.Single(After(Board(impaled: false), Play(picked, target: 0, plays: 1, Attack(baseDamage: 9))));
        Assert.Null(afterPicked.Unmodelled);
        Assert.Equal(91, afterPicked.Enemy(id: 0)!.Hp);
        // At an impaled target it's still unknown: the game's answer is 2 if it's a Wah Hammer, else 1.
        var impaled = Assert.Single(After(Board(impaled: true), Play(picked, target: 0, plays: 1, Attack(baseDamage: 9))));
        Assert.NotNull(impaled.Unmodelled);
    }
}
