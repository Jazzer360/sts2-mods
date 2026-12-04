using System.Text;
using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// Decision #560. A temporary Thorns power (Cho Barbs', beta's TemporaryThornsPower) lands as the Thorns its BeforeApplied gives (SimAdapter.TemporaryStatOf),
/// the power itself kept beside it, and its AfterSideTurnEnd read from its code: `if (base.Owner.Side != side)`: Flash(); PowerCmd.Remove(this);
/// `ThornsPower power = base.Owner.GetPower&lt;ThornsPower&gt;(); if (power != null) PowerCmd.ModifyAmount(power, -base.Amount, base.Owner, null)`. So the
/// Thorns stays through the enemies' attacks and goes as their turn ends. Before, it was Thorns alone, kept into the turns after.
/// </summary>
public class TemporaryThornsTests
{
    private static SimEnemy Attacker(int id, int hit, int hp = 40) =>
        new() { Id = id, Name = $"E{id}", Hp = hp, Hits = new() { hit }, Intent = new List<IntentHit> { new(Base: hit) }, IntendsToAttack = true };

    private static SimScript ChoBarbs(int thorns, bool temporary = true) =>
        ScriptBuilder.Play(ScriptBuilder.Card("Cho Barbs", SimCardType.Skill), target: Who.None, plays: 1,
            new ApplyPowerAction(PowerId.Thorns, thorns) { To = ApplyPowerAction.Where.You, Temporary = temporary ? PowerId.ChoBarbs : null });

    [Fact]
    public void ItsThornsHitThroughTheEnemiesTurnThenGo()
    {
        // Thorns 5, 2 of them Cho Barbs': the attack takes 5 back (40 to 35), then the enemies' turn end takes the 2 off.
        var state = new SimState { Enemies = { Attacker(id: 0, hit: 10) } };
        state.You.Hp = 60;
        state.You.Powers = PowerSet.Empty.With(PowerId.Thorns, amount: 5).With(PowerId.ChoBarbs, amount: 2);
        var after = Assert.Single(SimEngine.Run(state).Branches);
        Assert.Null(after.Unmodelled);
        Assert.Equal(35, after.Enemy(id: 0)!.Hp);
        Assert.Equal(3, after.You.Powers[PowerId.Thorns]);
        Assert.False(after.You.Powers.Has(PowerId.ChoBarbs));
    }

    [Fact]
    public void PlayedItLandsAsThornsAndGoes()
    {
        var state = new SimState { Enemies = { Attacker(id: 0, hit: 10) } };
        state.You.Hp = 60;
        var afterPlay = Assert.Single(ScriptBuilder.After(state, ChoBarbs(thorns: 2)));
        Assert.Equal(2, afterPlay.You.Powers[PowerId.Thorns]);
        Assert.Equal(2, afterPlay.You.Powers[PowerId.ChoBarbs]);
        var after = Assert.Single(SimEngine.Run(state, ChoBarbs(thorns: 2)).Branches);
        Assert.Equal(38, after.Enemy(id: 0)!.Hp);
        Assert.False(after.You.Powers.Has(PowerId.Thorns));
        Assert.False(after.You.Powers.Has(PowerId.ChoBarbs));
    }

    [Fact]
    public void WithNoThornsLeftNothingIsTakenBack()
    {
        // `if (power != null)`: no Thorns to change (none below 0), the power itself still goes.
        var state = new SimState { Enemies = { Attacker(id: 0, hit: 10) } };
        state.You.Hp = 60;
        state.You.Powers = PowerSet.Empty.With(PowerId.ChoBarbs, amount: 2);
        var after = Assert.Single(SimEngine.Run(state).Branches);
        Assert.Null(after.Unmodelled);
        Assert.False(after.You.Powers.Has(PowerId.Thorns));
        Assert.False(after.You.Powers.Has(PowerId.ChoBarbs));
    }

    /// <summary>
    /// 300 generated fights, each run twice: as before (its Thorns alone, a Cho Barbs play's Thorns with no power beside it) and read from its code (the
    /// power beside the Thorns): everything the turn shows (each branch's share, enemies, players, damage taken and block as the enemies' turn starts)
    /// is the same, and the Thorns after the enemies' turn end is the temporary part less.
    /// </summary>
    [Fact]
    public void TheTurnIsAsBeforeAndTheThornsGoAfterIt()
    {
        var acted = 0;
        for (var index = 0; index < 300; index++)
        {
            var (before, beforePlay, temporary) = Scenario(index, temporaryPower: false);
            var (read, readPlay, _) = Scenario(index, temporaryPower: true);
            var was = beforePlay == null ? SimEngine.Run(before) : SimEngine.Run(before, beforePlay);
            var now = readPlay == null ? SimEngine.Run(read) : SimEngine.Run(read, readPlay);
            Assert.Equal(Shown(was), Shown(now));
            for (var branch = 0; branch < now.Branches.Count; branch++)
            {
                // A fight won (Thorns killing the last attacker) or lost has no enemies' turn end to take it back at.
                if (now.Branches[branch].Died || was.Branches[branch].Died || now.Branches[branch].Enemies.All(enemy => !enemy.Alive)) continue;
                var thornsBefore = was.Branches[branch].You.Powers[PowerId.Thorns];
                Assert.Equal(Math.Max(0, thornsBefore - temporary), now.Branches[branch].You.Powers[PowerId.Thorns]);
                Assert.False(now.Branches[branch].You.Powers.Has(PowerId.ChoBarbs));
                if (temporary > 0) acted++;
            }
        }
        Assert.True(acted > 100, $"only {acted} branches had a temporary Thorns");
    }

    private static (SimState State, SimScript? Play, int Temporary) Scenario(int index, bool temporaryPower)
    {
        var random = new Random(10900 + index);
        var state = new SimState { TurnNumber = 1 };
        var enemies = random.Next(1, 4);
        for (var i = 0; i < enemies; i++)
        {
            var enemy = Attacker(id: i, hit: random.Next(2, 12), hp: random.Next(3, 30));
            if (random.Next(3) == 0) enemy.Hits = new() { random.Next(2, 6), random.Next(2, 6) };
            if (random.Next(4) == 0) enemy.IntendsToAttack = false;
            state.Enemies.Add(enemy);
        }
        state.You.Hp = random.Next(8, 60);
        state.You.MaxHp = 70;
        var thorns = random.Next(4) == 0 ? 0 : random.Next(1, 7);
        var onTheBoard = thorns > 0 && random.Next(2) == 0 ? random.Next(1, thorns + 1) : 0;
        if (thorns > 0) state.You.Powers = state.You.Powers.With(PowerId.Thorns, thorns);
        if (onTheBoard > 0 && temporaryPower) state.You.Powers = state.You.Powers.With(PowerId.ChoBarbs, onTheBoard);
        if (random.Next(3) == 0) state.You.Block = random.Next(1, 8);
        var played = random.Next(3) == 0 ? random.Next(2, 4) : 0;
        var play = played > 0 ? ChoBarbs(played, temporary: temporaryPower) : null;
        return (state, play, onTheBoard + played);
    }

    /// <summary>What the turn shows of an outcome: each branch's share, enemies, your HP, block and damage taken, and your block as the enemies' turn starts.</summary>
    private static string Shown(SimOutcome outcome)
    {
        var text = new StringBuilder();
        foreach (var branch in outcome.Branches)
        {
            text.Append(System.FormattableString.Invariant($"w {branch.Weight:0.####} "));
            foreach (var enemy in branch.Enemies) text.Append(enemy.Alive ? $"e{enemy.Id} {enemy.Hp}/{enemy.Block} " : $"e{enemy.Id} dead ");
            text.Append($"you {branch.You.Hp}/{branch.You.Block} taken {branch.Taken} at their turn {branch.BlockAtEnemyTurn}; ");
        }
        return text.ToString();
    }
}
