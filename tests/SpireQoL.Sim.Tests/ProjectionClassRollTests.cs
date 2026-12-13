using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// A creature the branches of a projection's phase have as different monsters (decision #598: SimEngine.ClassRolledIn, through Certain): one creature whose
/// class is a roll, named as each branch names it, its candidates each monster with its branches' share of the weight (a creature already of a rolled class
/// its own candidates' shares of it, alike monsters added up; even shares where the weights add up to none), the powers and fields every branch has alike,
/// its stun and next move where they agree (else its stun as it was, no next move), and its HP a roll where theirs differ or one already is.
/// </summary>
public class ProjectionClassRollTests
{
    private static SimState Before()
    {
        var state = new SimState { TurnNumber = 1 };
        state.You.Hp = 50;
        state.Enemies.Add(new SimEnemy { Id = 0, Name = "Summoner", Monster = "Summoner", Hp = 150 });
        return state;
    }

    private static SimEnemy Bot(string monster) => new()
    {
        Id = 1, Name = monster, Monster = monster, Hp = 18, MaxHp = 18, AddedBy = 0, Powers = PowerSet.Empty.With(PowerId.Minion, amount: 1),
    };

    /// <summary>The phase's branches, each with its weight and its bot, ending on what they share (<paramref name="shared"/>): its bot.</summary>
    private static SimEnemy Shared(IReadOnlyList<(double Weight, SimEnemy Bot)> branches, out SimState shared)
    {
        var before = Before();
        var states = branches.Select(each =>
        {
            var branch = before.Clone();
            branch.Weight = each.Weight;
            branch.Enemies.Add(each.Bot);
            return branch;
        }).ToList();
        shared = SimEngine.Certain(before, states);
        return shared.Enemy(id: 1)!;
    }

    private static SimEnemy Shared(params (double Weight, SimEnemy Bot)[] branches) => Shared(branches, out _);

    [Fact]
    public void ItsCandidatesAreTheMonstersByTheirBranchesShares()
    {
        // Weights that don't add up to one (a phase inside a branch of a roll): each its share of their total.
        var bot = Shared(out var shared, (0.1, Bot("Zapbot")), (0.3, Bot("Stabbot")));
        Assert.Null(shared.Unmodelled);
        Assert.Equal(("", true, "Zapbot or Stabbot", false), (bot.Monster, bot.ClassRolled, bot.Name, bot.HpRolled));
        Assert.Equal(0.25, bot.ClassCandidates![0].Chance, precision: 9);
        Assert.Equal(0.75, bot.ClassCandidates[1].Chance, precision: 9);
        Assert.Equal(1, bot.Powers[PowerId.Minion]);
    }

    private static SimEnemy Shared(out SimState shared, params (double Weight, SimEnemy Bot)[] branches) => Shared(branches, out shared);

    [Fact]
    public void AlikeMonstersAddUpAndARolledOneSplitsItsShare()
    {
        // Three branches: a Zapbot (1/4), a Stabbot (1/4), and a bot already a roll of Zapbot 1/3 or Guardbot 2/3 (1/2).
        var rolled = Bot("Guardbot");
        (rolled.Monster, rolled.ClassRolled, rolled.ClassCandidates) = ("", true, new List<(string, double)> { ("Zapbot", 1.0 / 3), ("Guardbot", 2.0 / 3) });
        var bot = Shared((0.25, Bot("Zapbot")), (0.25, Bot("Stabbot")), (0.5, rolled));
        var chances = bot.ClassCandidates!.ToDictionary(candidate => candidate.Monster, candidate => candidate.Chance);
        Assert.Equal(3, chances.Count);
        Assert.Equal(0.25 + 0.5 / 3, chances["Zapbot"], precision: 9);
        Assert.Equal(0.25, chances["Stabbot"], precision: 9);
        Assert.Equal(1.0 / 3, chances["Guardbot"], precision: 9);
    }

    [Fact]
    public void WeightsOfNoneGiveEachBranchAnEvenShare()
    {
        var bot = Shared((0.0, Bot("Zapbot")), (0.0, Bot("Stabbot")));
        Assert.Equal(new[] { ("Zapbot", 0.5), ("Stabbot", 0.5) }, bot.ClassCandidates);
    }

    [Fact]
    public void ItsPowersAreWhatEveryBranchsHasAlike()
    {
        var zapbot = Bot("Zapbot");
        zapbot.Powers = zapbot.Powers.With(PowerId.HighVoltage, amount: 2);
        zapbot.Fields = NamedCounts.Empty.With("charge", amount: 1);
        var stabbot = Bot("Stabbot");
        stabbot.Fields = NamedCounts.Empty.With("charge", amount: 1);
        var bot = Shared((0.5, zapbot), (0.5, stabbot));
        Assert.Equal("MinionPower 1", bot.Powers.ToString());
        Assert.Equal(1, bot.Fields["charge"]);
    }

    [Fact]
    public void ItsNextMoveIsKeptWhereTheyAgree()
    {
        SimEnemy Next(string monster, string? next)
        {
            var bot = Bot(monster);
            bot.NextMoveId = next;
            return bot;
        }
        Assert.Equal("ZAP", Shared((0.5, Next("Zapbot", "ZAP")), (0.5, Next("Stabbot", "ZAP"))).NextMoveId);
        Assert.Null(Shared((0.5, Next("Zapbot", "ZAP")), (0.5, Next("Stabbot", "STAB"))).NextMoveId);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void ItsStunIsKeptWhereTheyAgreeInEveryPart(int part)
    {
        // Both stunned alike (-1): kept. Else one part differs (whether stunned, the move named after it, its stunned move): as it was (not there: none).
        var stunnedMove = new SimStunnedMove("STUNNED", (state, _) => new[] { state });
        SimEnemy Stunned(string monster)
        {
            var bot = Bot(monster);
            (bot.Stunned, bot.NextAfterStun, bot.StunnedMove) = (true, "ZAP", stunnedMove);
            return bot;
        }
        var stabbot = Stunned("Stabbot");
        switch (part)
        {
            case 0: stabbot.Stunned = false; break;
            case 1: stabbot.NextAfterStun = "STAB"; break;
            case 2: stabbot.StunnedMove = stunnedMove with { Name = "OTHER" }; break;
        }
        var bot = Shared((0.5, Stunned("Zapbot")), (0.5, stabbot));
        Assert.Equal(part < 0 ? (true, "ZAP", stunnedMove) : (false, null, null), (bot.Stunned, bot.NextAfterStun, bot.StunnedMove));
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, true)]
    [InlineData(2, true)]
    [InlineData(3, true)]
    public void ItsHpIsARollWhereTheirsDifferOrOneIs(int way, bool rolled)
    {
        // 0: the same HP and max HP; 1: another HP; 2: another max HP; 3: the second's HP a roll already.
        var stabbot = Bot("Stabbot");
        switch (way)
        {
            case 1: stabbot.Hp = 19; break;
            case 2: stabbot.MaxHp = 19; break;
            case 3: stabbot.HpRolled = true; break;
        }
        Assert.Equal(rolled, Shared((0.5, Bot("Zapbot")), (0.5, stabbot)).HpRolled);
    }

    [Fact]
    public void ACreatureThereBeforeKeepsWhatItHadWhereTheMonstersDisagree()
    {
        // A creature there before the phase (Strength 2, a charge of 1, stunned with ZAP named after it) that each branch made another monster of, with
        // its own Strength, charge and stun: those as they were before.
        var before = Before();
        var stunnedMove = new SimStunnedMove("STUNNED", (state, _) => new[] { state });
        var was = Bot("Zapbot");
        was.Powers = was.Powers.With(PowerId.Strength, amount: 2);
        was.Fields = NamedCounts.Empty.With("charge", amount: 1);
        (was.Stunned, was.NextAfterStun, was.StunnedMove) = (true, "ZAP", stunnedMove);
        before.Enemies.Add(was);
        var zapbot = was.Clone();
        zapbot.Powers = zapbot.Powers.With(PowerId.Strength, amount: 3);
        zapbot.Fields = NamedCounts.Empty.With("charge", amount: 2);
        var stabbot = Bot("Stabbot");
        stabbot.Powers = stabbot.Powers.With(PowerId.Strength, amount: 4);
        stabbot.Fields = NamedCounts.Empty.With("charge", amount: 3);
        var first = before.Clone();
        first.Weight = 0.5;
        first.Enemies[1] = zapbot;
        var second = before.Clone();
        second.Weight = 0.5;
        second.Enemies[1] = stabbot;
        var bot = SimEngine.Certain(before, new List<SimState> { first, second }).Enemy(id: 1)!;
        Assert.True(bot.ClassRolled);
        Assert.Equal((2, 1), (bot.Powers[PowerId.Strength], bot.Fields["charge"]));
        Assert.Equal((true, "ZAP", stunnedMove), (bot.Stunned, bot.NextAfterStun, bot.StunnedMove));
    }

    /// <summary>A way a bot differs from another beyond its powers and fields.</summary>
    public enum Difference { Dead, InSlot, NotHittable, Escaped, KeptDead, AddedByAnother, DeathSetsOffNoFatal, Spawns, MoveRules, SetMoves }

    [Theory]
    [InlineData(Difference.Dead)]
    [InlineData(Difference.InSlot)]
    [InlineData(Difference.NotHittable)]
    [InlineData(Difference.Escaped)]
    [InlineData(Difference.KeptDead)]
    [InlineData(Difference.AddedByAnother)]
    [InlineData(Difference.DeathSetsOffNoFatal)]
    [InlineData(Difference.Spawns)]
    [InlineData(Difference.MoveRules)]
    [InlineData(Difference.SetMoves)]
    public void MonstersThatDifferInMoreThanWhatsSharedArentOneCreature(Difference difference)
    {
        // Decision #598: one creature whose class is a roll keeps what's shared of the branches' creatures (powers, fields, stun, next move, HP); one that
        // stands, lives, is reached, was added or dies otherwise in each, or whose own spawns, move rules or set moves go with its monster, can't be: the
        // phase is unknown, with why, never one creature that's half of each.
        var stabbot = Bot("Stabbot");
        switch (difference)
        {
            case Difference.Dead: stabbot.Hp = 0; break;
            case Difference.InSlot: stabbot.InSlot = true; break;
            case Difference.NotHittable: stabbot.Hittable = false; break;
            case Difference.Escaped: stabbot.Escaped = true; break;
            case Difference.KeptDead: stabbot.KeptDead = true; break;
            case Difference.AddedByAnother: stabbot.AddedBy = 2; break;
            case Difference.DeathSetsOffNoFatal: stabbot.DeathSetsOffFatal = false; break;
            case Difference.Spawns: stabbot.Spawns = new List<SimSpawn>(); break;
            case Difference.MoveRules: stabbot.Rules = new SimMoveRules(new MoveGraph(new Dictionary<string, MoveNode>(), InitialId: "STAB"), "STAB", Array.Empty<string>(), new HashSet<string>()); break;
            case Difference.SetMoves: stabbot.SetMoves = new Dictionary<string, SimMove?>(); break;
        }
        Shared(out var shared, (0.5, Bot("Zapbot")), (0.5, stabbot));
        Assert.Equal("a roll decides which monster joined (Zapbot or Stabbot), and they differ in more than their powers", shared.Unmodelled);
        // Each of these on the first branch's creature alike.
        Shared(out shared, (0.5, stabbot), (0.5, Bot("Zapbot")));
        Assert.Equal("a roll decides which monster joined (Stabbot or Zapbot), and they differ in more than their powers", shared.Unmodelled);
    }

    [Fact]
    public void AMonsterWhoseOwnCodeActsIsntOneCreatureWithAnother()
    {
        // The Queen's hooks are read from its code (decision #427): what it does in the fight is its own, so it can't be one creature with a Zapbot.
        Shared(out var shared, (0.5, Bot("Zapbot")), (0.5, Bot("Queen")));
        Assert.Equal("a roll decides which monster joined (Zapbot or Queen), and its own code acts in the fight", shared.Unmodelled);
        Shared(out shared, (0.5, Bot("Zapbot")), (0.5, Bot("Stabbot")));
        Assert.Null(shared.Unmodelled);
    }

    [Fact]
    public void AMonsterWhoseHooksArentReadIsntOneCreatureWithAnother()
    {
        // A monster whose own hooks a game update left unread (SimModels.MonsterUnreadReason) may act in the fight in a way that isn't simulated, so it
        // can't be one creature with a Zapbot either, in either branch order.
        var unread = ReadModelsFile.UnreadableMonster.Name;
        Shared(out var shared, (0.5, Bot("Zapbot")), (0.5, Bot(unread)));
        Assert.Equal($"a roll decides which monster joined (Zapbot or {unread}), and its own code acts in the fight", shared.Unmodelled);
        Shared(out shared, (0.5, Bot(unread)), (0.5, Bot("Zapbot")));
        Assert.Equal($"a roll decides which monster joined ({unread} or Zapbot), and its own code acts in the fight", shared.Unmodelled);
    }
}
