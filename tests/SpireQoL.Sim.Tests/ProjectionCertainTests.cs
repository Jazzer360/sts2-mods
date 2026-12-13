using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// What a projection's phase ends on where a roll left its branches apart (decision #308: SimEngine.Certain): one state, each branch's weight added up, an
/// unknown in any branch kept, and each followed number as every branch has it, or as it was before the phase where they differ: an enemy's powers, fields,
/// stun (whether it's stunned, its named move after, its stunned move) and HP (followed in the first enemy turn only: decision #571), each player's powers,
/// relics and fields.
/// </summary>
public class ProjectionCertainTests
{
    private static SimState Before()
    {
        var state = new SimState { TurnNumber = 1 };
        state.You.Hp = 50;
        state.You.Powers = PowerSet.Empty.With(PowerId.Strength, amount: 1);
        state.You.Relics = RelicSet.Empty.With(RelicId.Anchor, amount: 2);
        state.You.Fields = NamedCounts.Empty.With("counter", amount: 1);
        state.Enemies.Add(new SimEnemy
        {
            Id = 0, Name = "E0", Monster = "E0", Hp = 40,
            Powers = PowerSet.Empty.With(PowerId.Strength, amount: 2), Fields = NamedCounts.Empty.With("charge", amount: 1),
        });
        return state;
    }

    /// <summary>Two branches from <paramref name="before"/>, weights a quarter and three quarters, the second changed by <paramref name="change"/>.</summary>
    private static List<SimState> Apart(SimState before, Action<SimState> change, Action<SimState>? changeFirst = null)
    {
        var first = before.Clone();
        first.Weight = 0.25;
        changeFirst?.Invoke(first);
        var second = before.Clone();
        second.Weight = 0.75;
        change(second);
        return new List<SimState> { first, second };
    }

    [Fact]
    public void ItsWeightIsEveryBranchesTogether()
    {
        var before = Before();
        Assert.Equal(1.0, SimEngine.Certain(before, Apart(before, _ => { })).Weight, precision: 9);
    }

    [Fact]
    public void AnUnknownInALaterBranchStays()
    {
        var before = Before();
        var shared = SimEngine.Certain(before, Apart(before, branch => (branch.Unmodelled, branch.UnmodelledAtTheirTurnEnd) = ("why", "why at their turn's end")));
        Assert.Equal(("why", "why at their turn's end"), (shared.Unmodelled, shared.UnmodelledAtTheirTurnEnd));
    }

    [Fact]
    public void AnEnemysNumbersTheBranchesShareAreKept()
    {
        // Both branches gave the enemy the same: what they share, not what it was.
        var before = Before();
        void Change(SimState branch)
        {
            var enemy = branch.MutableEnemy(id: 0)!;
            enemy.Hp = 30;
            enemy.Powers = enemy.Powers.With(PowerId.Weak, amount: 1);
            enemy.Fields = enemy.Fields.With("charge", amount: 3);
            (enemy.Stunned, enemy.NextAfterStun) = (true, "SLAM");
        }
        var enemy = SimEngine.Certain(before, Apart(before, Change, changeFirst: Change)).Enemy(id: 0)!;
        Assert.Equal((30, 1, 3, true, "SLAM"), (enemy.Hp, enemy.Powers[PowerId.Weak], enemy.Fields["charge"], enemy.Stunned, enemy.NextAfterStun));
    }

    [Fact]
    public void AnEnemysHpTheBranchesDisagreeOnIsAsItWas()
    {
        var before = Before();
        // Each branch changed it, differently: neither branch's, as it was.
        Assert.Equal(40, SimEngine.Certain(before, Apart(before, branch => branch.MutableEnemy(id: 0)!.Hp = 30, changeFirst: branch => branch.MutableEnemy(id: 0)!.Hp = 35)).Enemy(id: 0)!.Hp);
    }

    [Fact]
    public void AnEnemysPowersAndFieldsTheBranchesDisagreeOnAreAsTheyWere()
    {
        var before = Before();
        Action<SimState> Change(int strength, int charge) => branch =>
        {
            var changed = branch.MutableEnemy(id: 0)!;
            changed.Powers = changed.Powers.With(PowerId.Strength, amount: strength);
            changed.Fields = changed.Fields.With("charge", amount: charge);
        };
        var enemy = SimEngine.Certain(before, Apart(before, Change(strength: 5, charge: 4), changeFirst: Change(strength: 6, charge: 7))).Enemy(id: 0)!;
        Assert.Equal((2, 1), (enemy.Powers[PowerId.Strength], enemy.Fields["charge"]));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void AnEnemysStunTheBranchesDisagreeOnInAnyPartIsAsItWas(int part)
    {
        // Each part alone: whether it's stunned, the move named after it, its stunned move. Every branch stunned the same way first, so the stun the first
        // branch has isn't what it was.
        var before = Before();
        var stunnedMove = new SimStunnedMove("STUNNED", (state, _) => new[] { state });
        void Stun(SimState branch)
        {
            var enemy = branch.MutableEnemy(id: 0)!;
            (enemy.Stunned, enemy.NextAfterStun, enemy.StunnedMove) = (true, "SLAM", stunnedMove);
        }
        var enemy = SimEngine.Certain(before, Apart(before, branch =>
        {
            Stun(branch);
            var changed = branch.MutableEnemy(id: 0)!;
            switch (part)
            {
                case 0: changed.Stunned = false; break;
                case 1: changed.NextAfterStun = "BITE"; break;
                default: changed.StunnedMove = stunnedMove with { Name = "OTHER" }; break;
            }
        }, changeFirst: Stun)).Enemy(id: 0)!;
        Assert.Equal((false, (string?)null, (SimStunnedMove?)null), (enemy.Stunned, enemy.NextAfterStun, enemy.StunnedMove));
    }

    [Fact]
    public void YourPowersRelicsAndFieldsTheBranchesDisagreeOnAreAsTheyWere()
    {
        var before = Before();
        Action<SimState> Change(int amount) => branch =>
        {
            var you = branch.MutablePlayer(Who.You);
            you.Powers = you.Powers.With(PowerId.Strength, amount: amount);
            you.Relics = you.Relics.With(RelicId.Anchor, amount: amount);
            you.Fields = you.Fields.With("counter", amount: amount);
        };
        // Each branch changed them, differently: neither branch's, as they were.
        var shared = SimEngine.Certain(before, Apart(before, Change(amount: 3), changeFirst: Change(amount: 4)));
        Assert.Equal((1, 2, 1), (shared.You.Powers[PowerId.Strength], shared.You.Relics[RelicId.Anchor], shared.You.Fields["counter"]));
    }

    [Fact]
    public void YourNumbersTheBranchesShareAreKept()
    {
        var before = Before();
        void Change(SimState branch)
        {
            var you = branch.MutablePlayer(Who.You);
            you.Powers = you.Powers.With(PowerId.Strength, amount: 3);
            you.Relics = you.Relics.With(RelicId.Anchor, amount: 1);
            you.Fields = you.Fields.With("counter", amount: 2);
        }
        var shared = SimEngine.Certain(before, Apart(before, Change, changeFirst: Change));
        Assert.Equal((3, 1, 2), (shared.You.Powers[PowerId.Strength], shared.You.Relics[RelicId.Anchor], shared.You.Fields["counter"]));
    }

    [Fact]
    public void APowerOnlySomeBranchesGaveIsLeftOutAndOneTheyGaveAlikeIsKept()
    {
        // Weak in the second branch only (an entry one set has and the first hasn't): not there before, so none. Vulnerable in both, alike: kept.
        var before = Before();
        var enemy = SimEngine.Certain(before, Apart(before,
            branch => branch.MutableEnemy(id: 0)!.Powers = branch.Enemy(id: 0)!.Powers.With(PowerId.Weak, amount: 1).With(PowerId.Vulnerable, amount: 2),
            changeFirst: branch => branch.MutableEnemy(id: 0)!.Powers = branch.Enemy(id: 0)!.Powers.With(PowerId.Vulnerable, amount: 2))).Enemy(id: 0)!;
        Assert.False(enemy.Powers.Has(PowerId.Weak));
        Assert.Equal(2, enemy.Powers[PowerId.Vulnerable]);
        // The other way round: only the first branch has it.
        enemy = SimEngine.Certain(before, Apart(before, _ => { },
            changeFirst: branch => branch.MutableEnemy(id: 0)!.Powers = branch.Enemy(id: 0)!.Powers.With(PowerId.Weak, amount: 1))).Enemy(id: 0)!;
        Assert.False(enemy.Powers.Has(PowerId.Weak));
    }

    [Fact]
    public void APowersDataTheBranchesDisagreeOnIsAsItWas()
    {
        // Same amount, different data (a power that keeps a number: decision #308's "what they keep").
        var before = Before();
        before.MutableEnemy(id: 0)!.Powers = before.Enemy(id: 0)!.Powers.With(PowerId.Strength, amount: 2, data: 1);
        var enemy = SimEngine.Certain(before, Apart(before,
            branch => branch.MutableEnemy(id: 0)!.Powers = branch.Enemy(id: 0)!.Powers.With(PowerId.Strength, amount: 2, data: 5),
            changeFirst: branch => branch.MutableEnemy(id: 0)!.Powers = branch.Enemy(id: 0)!.Powers.With(PowerId.Strength, amount: 2, data: 6))).Enemy(id: 0)!;
        Assert.Equal(1, enemy.Powers.DataOf(PowerId.Strength));
    }

    [Fact]
    public void APowerAtZeroInOneBranchAndNotInTheOtherIsAsItWas()
    {
        // An entry at 0 (one a power keeps at no amount) is there; another branch's lacking it differs. Before the phase it wasn't there: none.
        var before = Before();
        var enemy = SimEngine.Certain(before, Apart(before, _ => { },
            changeFirst: branch => branch.MutableEnemy(id: 0)!.Powers = branch.Enemy(id: 0)!.Powers.With(PowerId.Weak, amount: 0))).Enemy(id: 0)!;
        Assert.False(enemy.Powers.Has(PowerId.Weak));
    }

    [Fact]
    public void APowerTheFirstBranchLostAndAnotherKeptIsAsItWas()
    {
        // Strength 2 before; gone in the first branch, still 2 in the second: they differ, so it's as it was, though the first lacks it.
        var before = Before();
        var enemy = SimEngine.Certain(before, Apart(before, _ => { },
            changeFirst: branch => branch.MutableEnemy(id: 0)!.Powers = branch.Enemy(id: 0)!.Powers.Without(PowerId.Strength))).Enemy(id: 0)!;
        Assert.Equal(2, enemy.Powers[PowerId.Strength]);
    }

    [Fact]
    public void AStunTheBranchesDisagreeOnIsAsItWasWhereItWasStunned()
    {
        // Stunned before the phase, SLAM named after it; one branch's stun spent: stunned as it was.
        var before = Before();
        var stunnedMove = new SimStunnedMove("STUNNED", (state, _) => new[] { state });
        var stunned = before.MutableEnemy(id: 0)!;
        (stunned.Stunned, stunned.NextAfterStun, stunned.StunnedMove) = (true, "SLAM", stunnedMove);
        var enemy = SimEngine.Certain(before, Apart(before, branch =>
        {
            var spent = branch.MutableEnemy(id: 0)!;
            (spent.Stunned, spent.NextAfterStun, spent.StunnedMove) = (false, null, null);
        })).Enemy(id: 0)!;
        Assert.Equal((true, "SLAM", stunnedMove), (enemy.Stunned, enemy.NextAfterStun, enemy.StunnedMove));
    }

    [Fact]
    public void AStunTheBranchesDisagreeOnOfACreatureThatJoinedInEveryBranchIsNone()
    {
        // Not there before the phase: a stun only one branch gave it is none.
        var before = Before();
        void Joined(SimState branch) => branch.Enemies.Add(new SimEnemy { Id = 1, Name = "E1", Monster = "E1", Hp = 20 });
        var enemy = SimEngine.Certain(before, Apart(before, branch =>
        {
            Joined(branch);
            branch.MutableEnemy(id: 1)!.Stunned = true;
        }, changeFirst: Joined)).Enemy(id: 1)!;
        Assert.False(enemy.Stunned);
    }

    /// <summary>
    /// Off the moves the forecast gave it (decision #827: SimEnemy.OffItsForecast, set as a projection makes the stunned move of a stun gained there):
    /// kept where every branch has it alike, as it was where they differ, as a stun only some branches made is none.
    /// </summary>
    [Theory]
    [InlineData(false, true, true, true)]
    [InlineData(true, false, false, false)]
    [InlineData(false, true, false, false)]
    [InlineData(false, false, true, false)]
    [InlineData(true, true, false, true)]
    public void OffItsForecastIsAsEveryBranchHasItOrAsItWas(bool was, bool first, bool second, bool kept)
    {
        var before = Before();
        before.MutableEnemy(id: 0)!.OffItsForecast = was;
        var shared = SimEngine.Certain(before, Apart(before, branch => branch.MutableEnemy(id: 0)!.OffItsForecast = second, changeFirst: branch => branch.MutableEnemy(id: 0)!.OffItsForecast = first));
        Assert.Equal(kept, shared.Enemy(id: 0)!.OffItsForecast);
    }
}
