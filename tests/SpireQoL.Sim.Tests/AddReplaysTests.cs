using Xunit;
using static SpireQoL.Sim.Tests.ScriptBuilder;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// A play that adds replays to other cards of yours (CardModel.BaseReplayCount, decision #434): Soldier's Stew's every Strike, Transfigure's pick from your
/// hand, Hidden Gem's random card of your draw pile. What it changes this turn is what a later play of those cards in the turn does: an auto-play of
/// your hand's (Stampede, Simpleton) plays the card once more for each replay added. Where nothing later in the turn can play or price them, it changes
/// nothing the simulation follows; where something could, your pick is a branch per card it could be (decision #437), and a roll over your draw pile
/// that could meet it is unknown.
/// And Monologue's Strength set on the power it applied (decision #434): the power's copy gives what the card sets.
/// </summary>
public class AddReplaysTests
{
    private static SimEnemy Enemy(int hp) => new() { Id = 1, Name = "E1", Hp = hp, Hits = new() { 5 } };

    /// <summary>A Strike's play from your hand, as the adapter builds one: its attack in its body (each of its plays), its card play once.</summary>
    private static SimPlay StrikePlay(int handCard) => new()
    {
        Name = "StrikeIronclad", IsAttack = true, TargetId = 1, HandCard = handCard, HandDelta = -1,
        Card = new SimCardPlay(new SimCard("StrikeIronclad", SimCardType.Attack) { Tags = { SimCardTag.Strike } }, Who.You, Target: 1, PlayIndex: 0, PlayCount: 1, AutoPlay: false),
        Body = { Attack(baseDamage: 6) with { TargetId = 1 } },
    };

    private static SimHandCard StrikeCard(int id) => new()
    {
        Id = id, Name = "StrikeIronclad", IsAttack = true, Cost = 1, Card = new SimCard("StrikeIronclad", SimCardType.Attack) { Tags = { SimCardTag.Strike } },
        Plays = { StrikePlay(id) },
    };

    private static SimScript Stew(AddReplaysAction action) => Play(Card("SoldiersStew", SimCardType.Skill), target: Who.You, plays: 1, action);

    [Fact]
    public void SoldiersStewsReplayOnAStrikeStampedePlaysIsAPlayMore()
    {
        // SoldiersStew.OnUse: every card of its target player's with the Strike tag gets BaseReplayCount++; Stampede auto-plays that Strike at the end of
        // the turn, twice now: 12 damage to the enemy instead of 6.
        var state = new SimState { Enemies = { Enemy(hp: 50) } };
        state.You.Stampede = 1;
        state.You.AutoHand = new() { StrikeCard(id: 11) };
        Assert.Equal(44, SimEngine.Run(state).HpAtTurnEndMax(enemyId: 1));
        var stewed = SimEngine.Run(state, Stew(new AddReplaysAction(ReplaysTo.Tagged, Count: 1) { Tag = SimCardTag.Strike }));
        Assert.Equal(38, stewed.HpAtTurnEndMax(enemyId: 1));
        Assert.False(stewed.AnyUnmodelled);
        // A card without the tag keeps its plays.
        var defend = new SimHandCard { Id = 12, Name = "DefendIronclad", Cost = 1, Card = new SimCard("DefendIronclad", SimCardType.Skill) { Tags = { SimCardTag.Defend } },
            Plays = { new SimPlay { Name = "DefendIronclad", BlockAmount = 5, BlockGains = 1, HandCard = 12, HandDelta = -1 } } };
        var defended = new SimState { Enemies = { Enemy(hp: 50) } };
        defended.You.Stampede = 1;
        defended.You.Simpleton = 0;
        defended.You.AutoHand = new() { defend };
        var after = SimEngine.Run(defended, Stew(new AddReplaysAction(ReplaysTo.Tagged, Count: 1) { Tag = SimCardTag.Strike }));
        Assert.False(after.AnyUnmodelled);
    }

    [Fact]
    public void MonologuesStrengthSetsTheCopyItJustApplied()
    {
        // Monologue.OnPlay: monologuePower = PowerCmd.Apply<MonologuePower>(...); monologuePower.DynamicVars.Strength.BaseValue = its Power. Each Monologue is
        // a copy of its own (Instanced), keeping its own Strength (its read model's copy field): the newest copy's is set, an earlier one's stays.
        var monologue = Assert.IsType<ReadModel>(SimModels.Get(PowerId.Monologue.Name));
        var state = new SimState { Enemies = { Enemy(hp: 50) } };
        var apply = new ApplyPowerAction(PowerId.Monologue, Amount: 1) { To = ApplyPowerAction.Where.You };
        var once = After(state, Play(Card("Monologue", SimCardType.Skill), target: Who.None, plays: 1, apply, new SetAppliedPowerVarAction(PowerId.Monologue, Var: "StrengthPower", Value: 2))).Single();
        Assert.Equal(2, SimEngine.FieldsOf(once, Who.You)[monologue.CopyFieldKey(copy: 1, HookField.VarPrefix + "StrengthPower")]);
        var twice = After(once, Play(Card("Monologue", SimCardType.Skill), target: Who.None, plays: 1, apply, new SetAppliedPowerVarAction(PowerId.Monologue, Var: "StrengthPower", Value: 3))).Single();
        Assert.Equal(2, SimEngine.FieldsOf(twice, Who.You)[monologue.CopyFieldKey(copy: 1, HookField.VarPrefix + "StrengthPower")]);
        Assert.Equal(3, SimEngine.FieldsOf(twice, Who.You)[monologue.CopyFieldKey(copy: 2, HookField.VarPrefix + "StrengthPower")]);
        // Not applied (nothing landed): nothing set, nothing unknown.
        var none = After(state, Play(Card("Monologue", SimCardType.Skill), target: Who.None, plays: 1, new SetAppliedPowerVarAction(PowerId.Monologue, Var: "StrengthPower", Value: 2))).Single();
        Assert.Null(none.Unmodelled);
    }

    [Fact]
    public void MonologueReplayedWithACopyAlreadyThereGivesEachCopysStrengthFromThePlayAfterItLands()
    {
        // MonologuePower: each copy binds its Strength value as a card play starts (BeforeCardPlayed) and gives it as it ends (AfterCardPlayed); a copy
        // that lands during a play missed its start, so it gives nothing for that play. Copy 1 (Strength 2) is there; Monologue (Power 3) played twice:
        // play 1: copy 1 gives 2, copy 2 lands and is set to 3; play 2: copy 1 gives 2 and copy 2 gives 3 (set before play 2 started), copy 3 lands.
        // 7 Strength in all (TRACKER's "misses it by one": stale since decisions #196 and #434, each copy its own value, set on the copy that landed).
        var monologue = Assert.IsType<ReadModel>(SimModels.Get(PowerId.Monologue.Name));
        var state = new SimState { Enemies = { Enemy(hp: 50) } };
        var apply = new ApplyPowerAction(PowerId.Monologue, Amount: 1) { To = ApplyPowerAction.Where.You };
        var once = After(state, Play(Card("Monologue", SimCardType.Skill), target: Who.None, plays: 1, apply, new SetAppliedPowerVarAction(PowerId.Monologue, Var: "StrengthPower", Value: 2))).Single();
        Assert.Equal(0, once.You.Powers[PowerId.Strength]);
        var replayed = After(once, Play(Card("Monologue", SimCardType.Skill), target: Who.None, plays: 2, apply, new SetAppliedPowerVarAction(PowerId.Monologue, Var: "StrengthPower", Value: 3))).Single();
        Assert.Equal(7, replayed.You.Powers[PowerId.Strength]);
        Assert.Equal(3, SimEngine.FieldsOf(replayed, Who.You)[monologue.CopyFieldKey(copy: 3, HookField.VarPrefix + "StrengthPower")]);
        Assert.Null(replayed.Unmodelled);
    }

    [Fact]
    public void AReplayNothingLaterInTheTurnCanPlayChangesNothing()
    {
        // No auto-play this turn and a plain draw pile: the replays wait for a later turn's play, which no simulation reaches.
        var state = new SimState { Enemies = { Enemy(hp: 50) } };
        state.You.Draw = new SimDrawPile { Rest = { new SimDrawGroup(new SimDrawCard("plain"), Count: 5) } };
        foreach (var action in new[] { new AddReplaysAction(ReplaysTo.PickedFromHand, Count: 1), new AddReplaysAction(ReplaysTo.RandomInDrawPile, Count: 2),
                     new AddReplaysAction(ReplaysTo.Tagged, Count: 1) { Tag = SimCardTag.Strike } })
        {
            var outcome = SimEngine.Run(state, Play(Card("HiddenGem", SimCardType.Skill), target: Who.None, plays: 1, action));
            Assert.False(outcome.AnyUnmodelled);
            Assert.Equal(SimEngine.Run(state).TakenMax, outcome.TakenMax);
        }
    }

    [Fact]
    public void AReplayOnACardALaterAutoPlayCouldPlayIsUnknownWhereWhichCardIsARoll()
    {
        // Transfigure's pick from your hand with Stampede on: which card is your later decision, a branch per card it could be (decision #437): the one
        // Strike there, played twice by Stampede (PickBranchTests has the rest).
        var state = new SimState { Enemies = { Enemy(hp: 50) } };
        state.You.Stampede = 1;
        state.You.AutoHand = new() { StrikeCard(id: 11) };
        var picked = SimEngine.Run(state, Play(Card("Transfigure", SimCardType.Skill), target: Who.None, plays: 1, new AddReplaysAction(ReplaysTo.PickedFromHand, Count: 1)));
        Assert.False(picked.AnyUnmodelled);
        Assert.Equal(38, picked.HpAtTurnEndMax(enemyId: 1));
        // Hidden Gem's roll over your draw pile while a card you could draw would auto-play (a Strike with Hellraiser up: the play the adapter builds for it).
        var drawn = new SimState { Enemies = { Enemy(hp: 50) } };
        drawn.You.Draw = new SimDrawPile { Rest = { new SimDrawGroup(new SimDrawCard("strike") { Tags = new[] { SimCardTag.Strike }, Auto = StrikeCard(id: 12) }, Count: 2) } };
        Assert.True(SimEngine.Run(drawn, Play(Card("HiddenGem", SimCardType.Skill), target: Who.None, plays: 1, new AddReplaysAction(ReplaysTo.RandomInDrawPile, Count: 2))).AnyUnmodelled);
        // An empty draw pile: Hidden Gem's code returns first.
        drawn.You.Draw = new SimDrawPile();
        Assert.False(SimEngine.Run(drawn, Play(Card("HiddenGem", SimCardType.Skill), target: Who.None, plays: 1, new AddReplaysAction(ReplaysTo.RandomInDrawPile, Count: 2))).AnyUnmodelled);
    }
}
