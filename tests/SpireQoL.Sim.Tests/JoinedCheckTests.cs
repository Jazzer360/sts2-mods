using SpireQoL.Diagnostics;
using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// The forecast check's creatures that join mid-fight (decision #596): each branch's joined creatures (its enemies not on the board it started from)
/// against the game's: as many, each of the same monster, in a slot or not alike, alive or dead alike, with the same powers while it lives, and its HP and
/// max HP where they're known. Where the branches differ (Fabricator's pick), the check is held to the ones whose creatures joined.
/// </summary>
public class JoinedCheckTests
{
    private static SimSpawn Eye(params int[] hp) => new("Eye with Teeth", hp)
    {
        Monster = "EyeWithTeeth", Powers = PowerSet.Empty.With(PowerId.Illusion, amount: 1).With(PowerId.Minion, amount: 1), UniqueFromEarlier = true,
    };

    private static SimEnemy Fogmog(SimSpawn spawn) => new() { Id = 0, Name = "Fogmog", Monster = "Fogmog", Hp = 70, Move = new SimAction[] { new MoveSpawnAction(spawn) } };

    private static SimState Fight(params SimEnemy[] enemies)
    {
        var state = new SimState { TurnNumber = 1 };
        state.You.Hp = 50;
        state.You.MaxHp = 70;
        state.Enemies.AddRange(enemies);
        return state;
    }

    private static readonly PowerSet EyePowers = PowerSet.Empty.With(PowerId.Illusion, amount: 1).With(PowerId.Minion, amount: 1);

    private static JoinedCreature GameEye(int hp, PowerSet? powers = null) =>
        new(Monster: "EyeWithTeeth", Name: "Eye with Teeth", InSlot: false, Hp: hp, MaxHp: hp, Powers: powers ?? EyePowers);

    private static IReadOnlySet<int> OnBoard(SimState start) => start.Enemies.Select(enemy => enemy.Id).ToHashSet();

    [Theory]
    [InlineData(SimSpawnSlot.Named)]
    [InlineData(SimSpawnSlot.Outside)]
    [InlineData(SimSpawnSlot.Unread)]
    public void ACreatureADeathInTheEnemyTurnAddsStandsInTheSlotItsCodeNames(SimSpawnSlot slot)
    {
        // The Phrog Parasite's poison kills it as the enemies' turn starts, and Infested's Wrigglers join in wriggler1 to wriggler4, slots its encounter
        // lists (decision #887; reports #643 and #651: read as in none, and the fight's free slots then not known).
        var spawn = new SimSpawn("Wriggler", new[] { 17 }) { Source = PowerId.Infested, Monster = "Wriggler", UniqueFromEarlier = true, Slot = slot };
        var start = Fight(new SimEnemy
        {
            Id = 0, Name = "Phrog Parasite", Monster = "PhrogParasite", Hp = 5, InSlot = true, Spawns = new List<SimSpawn> { spawn },
            Powers = PowerSet.Empty.With(PowerId.Infested, amount: 1).With(PowerId.Poison, amount: 6),
        });
        start.EncounterSlots = 5;
        var branch = Assert.Single(SimEngine.Run(start).Branches);
        var joined = new JoinedCreature(Monster: "Wriggler", Name: "Wriggler", InSlot: true, Hp: 17, MaxHp: 17, Powers: PowerSet.Empty);
        var differs = JoinedCheck.Differs(branch, OnBoard(start), new[] { joined });
        if (slot == SimSpawnSlot.Named) Assert.Null(differs);
        else Assert.Contains("outside the encounter's slots, the game's in", differs);
        Assert.Equal(slot == SimSpawnSlot.Unread ? null : 5, branch.EncounterSlots);
    }

    [Fact]
    public void ACreatureThatJoinedAsABranchHadItIsAMatch()
    {
        var start = Fight(Fogmog(Eye(6)));
        var branch = Assert.Single(SimEngine.Run(start).Branches);
        Assert.Null(JoinedCheck.Differs(branch, OnBoard(start), new[] { GameEye(hp: 6) }));
    }

    [Fact]
    public void ACreatureNoBranchHasJoiningIsAMismatchAndSoIsOneThatNeverJoined()
    {
        // Never a skip: a creature joining that the forecast didn't have is what the check is for.
        var quiet = Fight(new SimEnemy { Id = 0, Name = "Biter", Monster = "Biter", Hp = 30, Hits = new() { 5 } });
        var branch = Assert.Single(SimEngine.Run(quiet).Branches);
        Assert.Equal("Eye with Teeth joined, the forecast had none", JoinedCheck.Differs(branch, OnBoard(quiet), new[] { GameEye(hp: 6) }));
        var adding = Fight(Fogmog(Eye(6)));
        var added = Assert.Single(SimEngine.Run(adding).Branches);
        Assert.Equal("none joined, the forecast had Eye with Teeth", JoinedCheck.Differs(added, OnBoard(adding), Array.Empty<JoinedCreature>()));
    }

    [Fact]
    public void ItsHpIsComparedOnlyWhereTheForecastKnowsIt()
    {
        var known = Fight(Fogmog(Eye(6)));
        var exact = Assert.Single(SimEngine.Run(known).Branches);
        Assert.Contains("the forecast's Eye with Teeth has 6 max HP", JoinedCheck.Differs(exact, OnBoard(known), new[] { GameEye(hp: 7) }));
        // An HP among several (decision #593): a roll, any of them matches.
        var rolled = Fight(Fogmog(Eye(5, 6, 7)));
        var branch = Assert.Single(SimEngine.Run(rolled).Branches);
        Assert.True(branch.Enemy(id: 1)!.HpRolled);
        Assert.Null(JoinedCheck.Differs(branch, OnBoard(rolled), new[] { GameEye(hp: 7) }));
    }

    [Fact]
    public void ItsPowersAreCompared()
    {
        var start = Fight(Fogmog(Eye(6)));
        var branch = Assert.Single(SimEngine.Run(start).Branches);
        var withoutMinion = PowerSet.Empty.With(PowerId.Illusion, amount: 1);
        Assert.EndsWith("the forecast's Eye with Teeth has 1 MinionPower", JoinedCheck.Differs(branch, OnBoard(start), new[] { GameEye(hp: 6, withoutMinion) }));
        var withStrength = EyePowers.With(PowerId.Strength, amount: 2);
        Assert.EndsWith("the forecast's Eye with Teeth has no StrengthPower", JoinedCheck.Differs(branch, OnBoard(start), new[] { GameEye(hp: 6, withStrength) }));
    }

    private static SimSpawn Bot(string monster) => new(monster, new[] { 18, 19 }) { Monster = monster, UniqueFromEarlier = true };

    [Fact]
    public void TheCheckIsHeldToTheBranchWhoseBotJoined()
    {
        // Fabricator's pick of a bot (no bot made yet: Zapbot or Stabbot, half each): only the branch that made the game's bot matches, so the check
        // narrows to it as it does to an auto-play's pick.
        var fabricator = new SimEnemy
        {
            Id = 0, Name = "Fabricator", Monster = "Fabricator", Hp = 150,
            Move = new SimAction[] { new MovePickSpawnAction(new[] { Bot("Zapbot"), Bot("Stabbot") }, Field: "_lastSpawned", LastNow: null) { AfterJoin = PowerSet.Empty.With(PowerId.Minion, amount: 1) } },
        };
        var start = Fight(fabricator);
        var branches = SimEngine.Run(start).Branches;
        Assert.Equal(2, branches.Count);
        var zapbot = new JoinedCreature(Monster: "Zapbot", Name: "Zapbot", InSlot: false, Hp: 19, MaxHp: 19, Powers: PowerSet.Empty.With(PowerId.Minion, amount: 1));
        var matching = branches.Where(branch => JoinedCheck.Differs(branch, OnBoard(start), new[] { zapbot }) == null).ToList();
        Assert.Equal("Zapbot", Assert.Single(matching).Enemy(id: 1)!.Monster);
        Assert.Equal("a Zapbot joined (19/19 HP, outside the encounter's slots, MinionPower 1) that the forecast doesn't have: the forecast's is a Stabbot",
            JoinedCheck.Differs(branches.Single(branch => branch.Enemy(id: 1)!.Monster == "Stabbot"), OnBoard(start), new[] { zapbot }));
    }

    private static SimEnemy Wriggler(int id, int hp) => new() { Id = id, Name = "Wriggler", Monster = "Wriggler", Hp = hp, MaxHp = hp, AddedBy = 0 };

    [Fact]
    public void CreaturesThatLookAlikeAreMatchedAsASetNeverByOrder()
    {
        // The simulator gives creatures that look alike their HPs lowest first (decision #580); the game's may have joined the other way round.
        var branch = Fight(new SimEnemy { Id = 0, Name = "Phrog Parasite", Monster = "PhrogParasite", Hp = 0 }, Wriggler(id: 1, hp: 17), Wriggler(id: 2, hp: 19));
        var onBoard = new HashSet<int> { 0 };
        JoinedCreature Game(int hp) => new(Monster: "Wriggler", Name: "Wriggler", InSlot: false, Hp: hp, MaxHp: hp, Powers: PowerSet.Empty);
        Assert.Null(JoinedCheck.Differs(branch, onBoard, new[] { Game(hp: 19), Game(hp: 17) }));
        Assert.Contains("has 17 max HP", JoinedCheck.Differs(branch, onBoard, new[] { Game(hp: 19), Game(hp: 18) }));
    }

    [Fact]
    public void ADeadOnesHpAndPowersArentComparedAndAnUnknownTurnEndLeavesOnlyWhatJoined()
    {
        var onBoard = new HashSet<int> { 0 };
        var dead = Wriggler(id: 1, hp: 17);
        dead.Hp = -3; // the simulator's overkill
        var branch = Fight(new SimEnemy { Id = 0, Name = "Phrog Parasite", Monster = "PhrogParasite", Hp = 0 }, dead);
        Assert.Null(JoinedCheck.Differs(branch, onBoard, new[] { new JoinedCreature(Monster: "Wriggler", Name: "Wriggler", InSlot: false, Hp: 0, MaxHp: 17, Powers: null) }));
        // Alive in the game: a mismatch, unless the enemies' turn's end met an unknown (decision #302), after which its HP isn't known.
        var living = new JoinedCreature(Monster: "Wriggler", Name: "Wriggler", InSlot: false, Hp: 4, MaxHp: 17, Powers: PowerSet.Empty);
        Assert.Contains("is dead as the enemy turn ends", JoinedCheck.Differs(branch, onBoard, new[] { living }));
        branch.UnmodelledAtTheirTurnEnd = "something at their turn's end";
        Assert.Null(JoinedCheck.Differs(branch, onBoard, new[] { living }));
        Assert.Contains("is a Wriggler", JoinedCheck.Differs(branch, onBoard, new[] { living with { Monster = "Zapbot", Name = "Zapbot" } }));
    }

    [Fact]
    public void AfterAPlayOnlyTheLivingAreHeldToEachOtherWithTheirBlock()
    {
        // The play check's (decision #904): the simulation keeps a creature that joined and died in the play, the game takes it off the board.
        var onBoard = new HashSet<int> { 0 };
        var died = Wriggler(id: 2, hp: 19);
        died.Hp = -4;
        var branch = Fight(new SimEnemy { Id = 0, Name = "Phrog Parasite", Monster = "PhrogParasite", Hp = 0 }, Wriggler(id: 1, hp: 17), died);
        SimState Game(int block)
        {
            var wriggler = Wriggler(id: 0, hp: 17);
            wriggler.Block = block;
            return Fight(wriggler);
        }
        Assert.Null(JoinedCheck.AfterAPlay(branch, onBoard, Game(block: 0), onBoardAfter: new HashSet<int>()));
        Assert.EndsWith("the forecast's Wriggler has 0 block", JoinedCheck.AfterAPlay(branch, onBoard, Game(block: 3), onBoardAfter: new HashSet<int>()));
        Assert.Equal("none joined, the forecast had Wriggler", JoinedCheck.AfterAPlay(branch, onBoard, Game(block: 0), onBoardAfter: new HashSet<int> { 0 }));
    }
}
