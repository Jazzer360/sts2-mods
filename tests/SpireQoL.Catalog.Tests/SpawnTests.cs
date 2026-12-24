using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Cards;
using MegaCrit.Sts2.Core.Models.Encounters;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.Models.Powers;
using SpireQoL.Procs.Programs;
using SpireQoL.Sim;
using Xunit;

namespace SpireQoL.Catalog.Tests;

/// <summary>
/// The creatures a death adds, read from code (decision #195: SimAdapter.SpawnsOf over each power's AfterDeath), and the powers a monster
/// starts with (its AfterAddedToRoom: SimAdapter.StartingPowers). They replaced the hand-written Surprise spawns (SurpriseSpawns), proven
/// equal on a real fight first; every creature any power's death adds on both branches is read or a reviewed gap.
/// </summary>
[Collection(GameFightCollection.Name)]
public class SpawnTests
{
    [Fact]
    public void SurprisesGremlinsAreReadFromItsCodeAsTheyWereWrittenByHand()
    {
        // The Gremlin Merc's Surprise: a Sneaky Gremlin, then the Fat Gremlin, each with every HP in its range no enemy has.
        var fight = new GameFight();
        var merc = fight.Combat.CreateCreature(ModelDb.Monster<GremlinMerc>().ToMutable(), CombatSide.Enemy, slot: null);
        fight.Combat.AddCreature(merc);
        ModelDb.Power<SurprisePower>().ToMutable().ApplyInternal(merc, amount: 1m);
        var spawns = SimAdapter.SpawnsOf(merc, fight.Combat);
        // What SurpriseSpawns gave (its formula, kept here): the two gremlins in the game's order, every free HP of each.
        var taken = fight.Combat.Enemies.Select(creature => creature.MaxHp).ToHashSet();
        string Expected(MonsterModel monster)
        {
            var range = Enumerable.Range(monster.MinInitialHp, monster.MaxInitialHp - monster.MinInitialHp + 1).ToList();
            var free = range.Where(hp => !taken.Contains(hp)).ToList();
            return $"{Combat.TurnEndModel.SafeTitle(monster)} {string.Join(",", free.Count == 0 ? range : free)}";
        }
        Assert.NotNull(spawns);
        Assert.Equal(new[] { Expected(ModelDb.Monster<SneakyGremlin>()), Expected(ModelDb.Monster<FatGremlin>()) },
            spawns.Select(spawn => $"{spawn.Name} {string.Join(",", spawn.Hp)}"));
        Assert.All(spawns, spawn => Assert.Equal(0, spawn.Powers.Count)); // neither gremlin's AfterAddedToRoom applies a power
        // Each keyed by its own CreatureCmd.Add (decision #345): two adds, two offsets.
        Assert.Equal(2, spawns.Select(spawn => spawn.At).Distinct().Count(at => at != null));
    }

    [Fact]
    public void SurprisesFatGremlinJoinsWithAHeistForEachThievery()
    {
        // SurprisePower.AfterDeath gives its Fat Gremlin a Heist for each Thievery on its owner (PowerCmd.Apply of a HeistPower, that Thievery's own
        // DynamicVars.Gold.IntValue) before adding it (decision #346): with none, none (the gremlins above); with two, both, each its own gold. The
        // Sneaky Gremlin, added in between, has none.
        var fight = new GameFight();
        var merc = fight.Combat.CreateCreature(ModelDb.Monster<GremlinMerc>().ToMutable(), CombatSide.Enemy, slot: null);
        fight.Combat.AddCreature(merc);
        ModelDb.Power<SurprisePower>().ToMutable().ApplyInternal(merc, amount: 1m);
        var thieveries = new[] { 15, 20 }.Select(gold =>
        {
            var thievery = ModelDb.Power<ThieveryPower>().ToMutable();
            thievery.ApplyInternal(merc, amount: 1m);
            thievery.DynamicVars.Gold.BaseValue = gold;
            return thievery;
        }).ToList();
        var spawns = SimAdapter.SpawnsOf(merc, fight.Combat)!;
        Assert.Equal(2, spawns.Count);
        Assert.All(spawns, spawn => Assert.Null(spawn.Unread));
        Assert.Equal(0, spawns[0].Powers.Count);
        Assert.Equal(thieveries.Sum(thievery => thievery.DynamicVars.Gold.IntValue), spawns[1].Powers[PowerId.Heist]);
    }

    [Fact]
    public void ACreatureWithoutADeathThatAddsOneAddsNone()
    {
        var fight = new GameFight();
        var byrdonis = fight.Combat.CreateCreature(ModelDb.Monster<Byrdonis>().ToMutable(), CombatSide.Enemy, slot: null);
        fight.Combat.AddCreature(byrdonis);
        Assert.Null(SimAdapter.SpawnsOf(byrdonis, fight.Combat));
    }

    public static TheoryData<string> Branches => new() { "beta", "main" };

    [Theory]
    [MemberData(nameof(Branches))]
    public void EveryCreatureADeathAddsIsReadOrAReviewedGap(string branch)
    {
        var path = branch == "main" ? BranchCode.MainPath : BranchCode.BetaPath;
        if (!File.Exists(path)) return;
        var code = BranchCode.Of(path);
        var found = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var power in code.Models().Where(type => type.Namespace == "MegaCrit.Sts2.Core.Models.Powers"))
        {
            var program = ProgramReader.Read(power, code.Read, "AfterDeath");
            foreach (var step in program.Steps)
            {
                var inLoop = step is LoopStep;
                foreach (var add in (step is LoopStep loop ? loop.Body : new[] { step }).OfType<CommandStep>().Where(command => command.Command.FullName == "CreatureCmd.Add"))
                {
                    var madeClass = add.Values.Count > 0 ? ProgramReader.MadeMonster(add.Values[0]) : null;
                    found.Add($"{power.Name}: " + (SimAdapter.SpawnedMonster(add) ?? (madeClass != null ? madeClass + " set up before it joins" : "unread")) + (inLoop ? " in a counter loop" : ""));
                }
            }
        }
        Assert.Equal(new[] { "InfestedPower: Wriggler set up before it joins in a counter loop", "StockPower: Axebot set up before it joins", "SurprisePower: FatGremlin", "SurprisePower: SneakyGremlin" }, found);
    }

    [Fact]
    public void InfestedAddsFourWrigglersEachWithAnHpNoneBeforeItTook()
    {
        // InfestedPower.AfterDeath: four times, (Wriggler)ModelDb.Monster<Wriggler>().ToMutable(), StartStunned = true, CreatureCmd.Add: each made as it's
        // added (CombatState.CreateCreature: SetUniqueMonsterHpValue over the enemies then), so each has an HP none of the earlier ones took.
        var fight = new GameFight();
        var parasite = fight.Combat.CreateCreature(ModelDb.Monster<PhrogParasite>().ToMutable(), CombatSide.Enemy, slot: null);
        fight.Combat.AddCreature(parasite);
        ModelDb.Power<InfestedPower>().ToMutable().ApplyInternal(parasite, amount: 1m);
        var spawns = SimAdapter.SpawnsOf(parasite, fight.Combat);
        Assert.NotNull(spawns);
        var wriggler = ModelDb.Monster<Wriggler>();
        var range = Enumerable.Range(wriggler.MinInitialHp, wriggler.MaxInitialHp - wriggler.MinInitialHp + 1).Where(hp => hp != parasite.MaxHp).ToList();
        Assert.Equal(4, spawns.Count);
        Assert.All(spawns, spawn =>
        {
            Assert.Equal(PowerId.Infested, spawn.Source);
            Assert.Equal(nameof(Wriggler), spawn.Monster);
            Assert.Equal(range, spawn.Hp);
            Assert.True(spawn.UniqueFromEarlier);
            Assert.Equal(0, spawn.Powers.Count);
            // Decision #830: its first move (StartStunned: Spawned, an ordinary move) can transition away, so a stun as it joins takes; so can the
            // move it holds before its first roll.
            Assert.True(spawn.RolledCanTransitionAway);
            Assert.True(spawn.UnrolledCanTransitionAway);
        });
    }

    [Fact]
    public void EveryMonstersNextMoveAsItJoinsIsRead()
    {
        // Decision #830: what a stun on a creature that joins asks (MoveState.CanTransitionAway), read for every monster as CreatureCmd.Add leaves it:
        // the move it holds before its first roll (the enemies' turn), and its first move (the players' turn). A first move it must make once
        // first (MustPerformOnceBeforeTransitioning) would be false: none is, today; one whose first moves differ there would be unread.
        var fight = new GameFight();
        var unread = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var type in typeof(MonsterModel).Assembly.GetTypes().Where(type => typeof(MonsterModel).IsAssignableFrom(type) && !type.IsAbstract))
        {
            var (rolled, unrolled) = SimAdapter.JoiningCanTransitionAway(type, properties: Array.Empty<(string, object?)>(), fight.Combat);
            if (rolled != true) unread.Add($"{type.Name}: first move {rolled?.ToString() ?? "unread"}");
            if (unrolled != true) unread.Add($"{type.Name}: before its first roll {unrolled?.ToString() ?? "unread"}");
        }
        Assert.Empty(unread);
    }

    [Fact]
    public void StocksNextAxebotHasOneStockLessAndTheHpThatGives()
    {
        // StockPower.AfterDeath while Amount > 0: (Axebot)ModelDb.Monster<Axebot>().ToMutable(), StockAmount = Amount - 1, CreatureCmd.Add. Axebot's
        // MinInitialHp is its base + RespawnCount (2 - StockAmount) × 10; its AfterAddedToRoom applies Stock of its StockAmount while above 0.
        var fight = new GameFight();
        var axebot = fight.Combat.CreateCreature(ModelDb.Monster<Axebot>().ToMutable(), CombatSide.Enemy, slot: null);
        fight.Combat.AddCreature(axebot);
        ModelDb.Power<StockPower>().ToMutable().ApplyInternal(axebot, amount: 2m);
        var spawns = SimAdapter.SpawnsOf(axebot, fight.Combat);
        var next = (Axebot)ModelDb.Monster<Axebot>().ToMutable();
        next.StockAmount = 1;
        Assert.NotNull(spawns);
        var spawn = Assert.Single(spawns);
        Assert.Equal(PowerId.Stock, spawn.Source);
        Assert.Equal(new[] { next.MinInitialHp }, spawn.Hp);
        Assert.Equal(1, spawn.Powers[PowerId.Stock]);
        // The last Axebot's (Stock 1): its next has none, and an HP 10 higher again.
        var last = fight.Combat.CreateCreature(ModelDb.Monster<Axebot>().ToMutable(), CombatSide.Enemy, slot: null);
        fight.Combat.AddCreature(last);
        ModelDb.Power<StockPower>().ToMutable().ApplyInternal(last, amount: 1m);
        var final = Assert.Single(SimAdapter.SpawnsOf(last, fight.Combat)!);
        Assert.Equal(next.MinInitialHp + 10, final.Hp.Single());
        Assert.False(final.Powers.Has(PowerId.Stock));
        Assert.Null(final.Spawns); // it joins with no Stock: its death adds none
    }

    [Fact]
    public void TheNextAxebotsOwnNextIsReadFromTheStockItJoinsWith()
    {
        // Decision #555: the next Axebot's own death (its Stock 1, its AfterAddedToRoom's) is read as a board creature's is, on a creature made off the
        // board with that Stock: the last Axebot (StockAmount 0: no Stock, 10 HP more again), read with Stock 1. Nothing joins the fight to read it.
        var fight = new GameFight();
        var axebot = fight.Combat.CreateCreature(ModelDb.Monster<Axebot>().ToMutable(), CombatSide.Enemy, slot: null);
        fight.Combat.AddCreature(axebot);
        ModelDb.Power<StockPower>().ToMutable().ApplyInternal(axebot, amount: 2m);
        var enemies = fight.Combat.Enemies.Count;
        var next = Assert.Single(SimAdapter.SpawnsOf(axebot, fight.Combat)!);
        var lastAxebot = Assert.Single(next.Spawns!);
        var expected = (Axebot)ModelDb.Monster<Axebot>().ToMutable();
        expected.StockAmount = 0;
        Assert.Equal((PowerId.Stock, nameof(Axebot), expected.MinInitialHp, 1), (lastAxebot.Source!.Value, lastAxebot.Monster, lastAxebot.Hp.Single(), lastAxebot.ReadAtAmount));
        Assert.Null(lastAxebot.Unread);
        Assert.Equal(0, lastAxebot.Powers.Count);
        Assert.Null(lastAxebot.Spawns);
        Assert.Equal(enemies, fight.Combat.Enemies.Count);
    }

    [Fact]
    public void StocksNextAxebotIsReadWithTheAmountItsDeathAsksAsItRuns()
    {
        // StockPower.AfterDeath tests its own Amount (> 0) and sets the next Axebot up from it (StockAmount = Amount - 1): a play can change it before the
        // death, so it's never decided on the board alone (decision #315). Each spawn keeps the amount it was read with (the death asks it as it runs);
        // a test of it that doesn't hold on the board is asked as it dies too: listed unread, never a death that adds nothing.
        var fight = new GameFight();
        var axebot = fight.Combat.CreateCreature(ModelDb.Monster<Axebot>().ToMutable(), CombatSide.Enemy, slot: null);
        fight.Combat.AddCreature(axebot);
        ModelDb.Power<StockPower>().ToMutable().ApplyInternal(axebot, amount: 2m);
        Assert.Equal(2, Assert.Single(SimAdapter.SpawnsOf(axebot, fight.Combat)!).ReadAtAmount);
        var empty = fight.Combat.CreateCreature(ModelDb.Monster<Axebot>().ToMutable(), CombatSide.Enemy, slot: null);
        fight.Combat.AddCreature(empty);
        // A Stock of none on the board (as a play could leave it: the game removes it at 0, so set here past its apply).
        var none = ModelDb.Power<StockPower>().ToMutable();
        none.ApplyInternal(empty, amount: 1m);
        none.SetAmount(0, silent: true);
        var unread = Assert.Single(SimAdapter.SpawnsOf(empty, fight.Combat)!);
        Assert.Equal(PowerId.Stock, unread.Source);
        Assert.Equal(SimAdapter.SpawnGaps["asked as it dies"], unread.Unread);
        // Infested's and Surprise's read only what the death is given: nothing to ask again.
        var parasite = fight.Combat.CreateCreature(ModelDb.Monster<PhrogParasite>().ToMutable(), CombatSide.Enemy, slot: null);
        fight.Combat.AddCreature(parasite);
        ModelDb.Power<InfestedPower>().ToMutable().ApplyInternal(parasite, amount: 1m);
        Assert.All(SimAdapter.SpawnsOf(parasite, fight.Combat)!, spawn => Assert.Null(spawn.ReadAtAmount));
    }

    /// <summary>
    /// The slot each creature a death adds joins in is read from its code (decision #887), as the game gives it: Infested's four in
    /// PhrogParasiteElite.GetWrigglerSlotName(i), its loop's counter; Stock's next Axebot in its owner's own slot, and the one after it in the same;
    /// Surprise's Fat Gremlin in the one it was made with (CombatState.CreateCreature's), its Sneaky Gremlin in the one its add names. One of the
    /// encounter's slots where it lists that name, outside them where it doesn't, never unread.
    /// </summary>
    [Fact]
    public void ACreatureADeathAddsJoinsInTheSlotItsCodeNames()
    {
        static List<SimSpawn> SpawnsIn<TEncounter, TMonster, TPower>(string? slot) where TEncounter : EncounterModel where TMonster : MonsterModel where TPower : PowerModel
        {
            var fight = InEncounter<TEncounter>();
            var dying = fight.Combat.CreateCreature(ModelDb.Monster<TMonster>().ToMutable(), CombatSide.Enemy, slot);
            fight.Combat.AddCreature(dying);
            ModelDb.Power<TPower>().ToMutable().ApplyInternal(dying, amount: 2m);
            return SimAdapter.SpawnsOf(dying, fight.Combat)!;
        }
        static IEnumerable<SimSpawnSlot> Slots(List<SimSpawn> spawns) => spawns.Select(spawn => spawn.Slot);
        Assert.Equal(Enumerable.Repeat(SimSpawnSlot.Named, 4), Slots(SpawnsIn<PhrogParasiteElite, PhrogParasite, InfestedPower>(slot: "phrog")));
        // The Gremlin Merc's own encounter names "sneaky" and "fat" but lists no slots: outside, as the game's Slots.Contains has them.
        Assert.Equal(new[] { SimSpawnSlot.Outside, SimSpawnSlot.Outside }, Slots(SpawnsIn<GremlinMercNormal, GremlinMerc, SurprisePower>(slot: "merc")));
        var next = Assert.Single(SpawnsIn<AxebotsNormal, Axebot, StockPower>(slot: "front"));
        Assert.Equal(SimSpawnSlot.Named, next.Slot);
        Assert.Equal(SimSpawnSlot.Named, Assert.Single(next.Spawns!).Slot);
        // The same deaths where the encounter lists no such slot, and an Axebot in no slot of its own: outside, never unread.
        Assert.Equal(Enumerable.Repeat(SimSpawnSlot.Outside, 4), Slots(SpawnsIn<AxebotsNormal, PhrogParasite, InfestedPower>(slot: null)));
        Assert.Equal(Enumerable.Repeat(SimSpawnSlot.Outside, 2), Slots(SpawnsIn<AxebotsNormal, GremlinMerc, SurprisePower>(slot: null)));
        var unslotted = Assert.Single(SpawnsIn<AxebotsNormal, Axebot, StockPower>(slot: null));
        Assert.Equal((SimSpawnSlot.Outside, SimSpawnSlot.Outside), (unslotted.Slot, Assert.Single(unslotted.Spawns!).Slot));
    }

    /// <summary>
    /// The play check holds the creatures a play's kill brings in to the game's (decision #904): the game's own four Wrigglers, made in the slots Infested's code
    /// names, against what the simulation of the kill adds; one outside its slot, one missing, or one with a power the prediction doesn't have is told.
    /// </summary>
    [Fact]
    public void ThePlayCheckHoldsTheWrigglersAKillBringsInToTheGames()
    {
        var fight = InEncounter<PhrogParasiteElite>();
        fight.Me.PlayerCombatState!.Energy = 3;
        var parasite = fight.Combat.CreateCreature(ModelDb.Monster<PhrogParasite>().ToMutable(), CombatSide.Enemy, slot: "phrog");
        fight.Combat.AddCreature(parasite);
        ModelDb.Power<InfestedPower>().ToMutable().ApplyInternal(parasite, amount: 1m);
        parasite.SetCurrentHpInternal(5);
        var strike = fight.Add<StrikeIronclad>();
        var start = SimAdapter.Build(fight.Me, fight.Combat, out var ids);
        var play = SimAdapter.Play(strike, fight.Me, fight.Combat, ids, targetId: ids[parasite]);
        SimEngine.ApplyPlayTo(start, play, out var branches, out _);

        // What each outcome of the kill (a branch per set of HPs) says of the game's creatures: none where that outcome is what happened.
        List<string> Joined(params string[] slots)
        {
            // Each made as the ones before it are in (its HP one none of them took), the parasite taken off after.
            var added = new List<MegaCrit.Sts2.Core.Entities.Creatures.Creature>();
            foreach (var slot in slots)
            {
                added.Add(fight.Combat.CreateCreature(ModelDb.Monster<Wriggler>().ToMutable(), CombatSide.Enemy, slot));
                fight.Combat.AddCreature(added[^1]);
            }
            if (fight.Combat.Enemies.Contains(parasite)) fight.Combat.RemoveCreature(parasite);
            var after = SimAdapter.Build(fight.Me, fight.Combat, out var afterIds);
            foreach (var wriggler in added) fight.Combat.RemoveCreature(wriggler);
            return branches.Select(branch => Diagnostics.ProcAudit.StateDifferences(branch, after, ids, afterIds, start.You, drawn: null, what: "after play")
                .SingleOrDefault(difference => difference.StartsWith("after play joined creature", StringComparison.Ordinal)) ?? "").ToList();
        }
        var named = Enumerable.Range(0, 4).Select(PhrogParasiteElite.GetWrigglerSlotName).ToArray();
        Assert.Contains("", Joined(named));
        var outside = Joined(named[0], named[1], named[2], "elsewhere");
        Assert.DoesNotContain("", outside);
        Assert.Contains(outside, difference => difference.EndsWith("is in the encounter's slots, the game's outside", StringComparison.Ordinal));
        Assert.All(Joined(named[0], named[1], named[2]), difference => Assert.Contains("Wriggler, Wriggler, Wriggler joined, the forecast had", difference));
    }

    /// <summary>
    /// Each of Infested's Wrigglers is read with its own round's slot, so an encounter that lists only some of them puts only those in one: the counter
    /// the slot's name is made of is the round's (i, from 0), never the same for all four.
    /// </summary>
    [Fact]
    public void ALoopsCounterNamesEachRoundsSlot()
    {
        GameModels.EnsureLoaded();
        var fight = InEncounter<PhrogParasiteElite>();
        var parasite = fight.Combat.CreateCreature(ModelDb.Monster<PhrogParasite>().ToMutable(), CombatSide.Enemy, slot: "phrog");
        fight.Combat.AddCreature(parasite);
        var infested = ModelDb.Power<InfestedPower>().ToMutable();
        infested.ApplyInternal(parasite, amount: 1m);
        var program = ModelPrograms.Of(typeof(InfestedPower), "AfterDeath");
        var loop = Assert.Single(program.Steps.OfType<LoopStep>());
        var add = Assert.Single(loop.Body.OfType<CommandStep>(), command => command.Command.FullName == "CreatureCmd.Add");
        var names = Enumerable.Range(0, 4).Select(round =>
            SimAdapter.SlotOf(add, fight.Combat, ProgramBoard.Of(infested), program, SimAdapter.InRound(loop, round, new Dictionary<string, object?>())).Name);
        Assert.Equal(Enumerable.Range(0, 4).Select(PhrogParasiteElite.GetWrigglerSlotName), names);
    }

    /// <summary>
    /// Every slot a power's death or a monster's move gives a creature it adds is of a kind the adapter reads (decision #887), on both branches: listed
    /// here as the code has it, so a new spawner's slot is seen before a fight's free slots go unknown on it (SimSpawnSlot.Unread).
    /// </summary>
    [Theory]
    [MemberData(nameof(Branches))]
    public void EverySpawnersSlotIsOfAKindThatIsRead(string branch)
    {
        var path = branch == "main" ? BranchCode.MainPath : BranchCode.BetaPath;
        if (!File.Exists(path)) return;
        var code = BranchCode.Of(path);
        var found = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var model in code.Models().Where(type => type.Namespace is "MegaCrit.Sts2.Core.Models.Powers" or "MegaCrit.Sts2.Core.Models.Monsters"))
            foreach (var method in model.GetMethods(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.DeclaredOnly)
                         .Where(method => method.ReturnType.Name == "Task" && !method.IsAbstract).Select(method => method.Name).Distinct())
                foreach (var add in ProgramReader.Read(model, code.Read, method).All().OfType<CommandStep>().Where(command => command.Command.FullName == "CreatureCmd.Add"))
                    found.Add($"{model.Name}.{method}: " + SimAdapter.SlotKindOf(add));
        Assert.DoesNotContain(found, entry => entry.EndsWith(nameof(SimSpawnSlot.Unread), StringComparison.Ordinal));
        Assert.Contains("InfestedPower.AfterDeath: GetWrigglerSlotName(i)", found);
        Assert.Contains("StockPower.AfterDeath: this.Owner.SlotName", found);
        Assert.Contains("SurprisePower.AfterDeath: \"fat\"", found);
        Assert.Contains("SurprisePower.AfterDeath: \"sneaky\"", found);
    }

    /// <summary>
    /// A projection rolls a creature that joins in it from its monster's rules as they're read on one in no slot (SimAdapter.MonsterRules). Rules that ask
    /// its own slot (`base.Creature.SlotName == "wriggler1"`) would be wrong for it: no monster's move adds one with such rules, on either branch (only
    /// Infested's death adds the Wrigglers, whose moves change nothing any other enemy's forecast shows: decisions #826, #909). A game update whose move
    /// does fails here.
    /// </summary>
    [Theory]
    [MemberData(nameof(Branches))]
    public void NoMoveAddsACreatureWhoseMovesAskItsSlot(string branch)
    {
        const System.Reflection.BindingFlags all = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public
            | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.DeclaredOnly;
        var path = branch == "main" ? BranchCode.MainPath : BranchCode.BetaPath;
        if (!File.Exists(path)) return;
        var code = BranchCode.Of(path);
        var asksItsSlot = new SortedSet<string>(StringComparer.Ordinal);
        var named = new List<(string By, string Monster)>();
        foreach (var monster in code.Models().Where(type => type.Namespace == "MegaCrit.Sts2.Core.Models.Monsters"))
            foreach (var method in new[] { monster }.Concat(monster.GetNestedTypes(all)).SelectMany(type => type.GetMethods(all)).Where(method => method.GetMethodBody() != null))
            {
                var instructions = code.Read(method);
                for (var i = 0; i < instructions.Count; i++)
                {
                    if (instructions[i].Member is not { } member) continue;
                    if (member.Name == "get_SlotName" && i > 0 && instructions[i - 1].Member is { Name: "get_Creature", DeclaringType: "MonsterModel" }) asksItsSlot.Add(monster.Name);
                    foreach (var made in member.GenericArguments) named.Add((monster.Name, made));
                }
            }
        Assert.Contains(nameof(Wriggler), asksItsSlot);
        Assert.Contains(named, add => add == ("Ovicopter", "ToughEgg"));
        var added = named.Where(add => asksItsSlot.Contains(add.Monster) && add.By != add.Monster).Select(add => $"{add.By} names {add.Monster}").Distinct().ToList();
        Assert.True(added.Count == 0, "Monsters whose code names one whose moves ask its slot (read that creature's rules with its slot: SimAdapter.MonsterRules): " + string.Join(", ", added));
    }

    private static GameFight InEncounter<TEncounter>() where TEncounter : EncounterModel
    {
        var fight = new GameFight();
        typeof(CombatState).GetField("_encounter", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.SetValue(fight.Combat, ModelDb.Encounter<TEncounter>().ToMutable());
        return fight;
    }

    /// <summary>
    /// A creature a death adds joins doing nothing this turn (SimEngine.Spawn adds it with no hits): its first move, as its class's move rules make it
    /// for the monster set up as the death's code sets it up, has no attack intent (the Wrigglers' and gremlins' SPAWNED_MOVE, the next Axebot's Boot
    /// Up: block and Strength, after every other enemy's move, as it joins last).
    /// </summary>
    [Fact]
    public void ACreatureADeathAddsAttacksNoOneThisTurn()
    {
        GameModels.EnsureLoaded();
        static MegaCrit.Sts2.Core.MonsterMoves.MonsterMoveStateMachine.MonsterState FirstOf(MonsterModel monster)
        {
            var machine = monster.GetType().GetMethod("GenerateMoveStateMachine", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(monster, null)!;
            return (MegaCrit.Sts2.Core.MonsterMoves.MonsterMoveStateMachine.MonsterState)machine.GetType().GetField("_initialState", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(machine)!;
        }
        var wriggler = (Wriggler)ModelDb.Monster<Wriggler>().ToMutable();
        wriggler.StartStunned = true;
        var axebot = (Axebot)ModelDb.Monster<Axebot>().ToMutable();
        axebot.StockAmount = 1;
        foreach (var monster in new MonsterModel[] { wriggler, axebot, ModelDb.Monster<SneakyGremlin>().ToMutable(), ModelDb.Monster<FatGremlin>().ToMutable() })
        {
            var first = Assert.IsType<MegaCrit.Sts2.Core.MonsterMoves.MonsterMoveStateMachine.MoveState>(FirstOf(monster));
            Assert.DoesNotContain(first.Intents, intent => intent is MegaCrit.Sts2.Core.MonsterMoves.Intents.AttackIntent);
        }
    }

    [Fact]
    public void EveryMonstersStartingPowersAreReadOrReviewed()
    {
        // A monster's AfterAddedToRoom powers on itself, read on its class (what a creature joining mid-fight starts with).
        GameModels.EnsureLoaded();
        var gaps = new List<string>();
        foreach (var monster in ModelDb.All.OfType<MonsterModel>()) SimAdapter.StartingPowers(monster.GetType(), monster, gaps);
        var unreviewed = gaps.Where(gap => !StartingPowerGaps.ContainsKey(gap)).ToList();
        Assert.True(unreviewed.Count == 0, "Starting powers not read, unreviewed:\n" + string.Join("\n", unreviewed));
        var stale = StartingPowerGaps.Keys.Where(gap => !gaps.Contains(gap)).ToList();
        Assert.True(stale.Count == 0, "Reviewed, but read now:\n" + string.Join("\n", stale));
    }

    /// <summary>Powers a monster's AfterAddedToRoom gives that aren't read as a spawn's starting powers, and why that's right.</summary>
    private static readonly Dictionary<string, string> StartingPowerGaps = new()
    {
        ["Aeonglass: PowerCmd.Apply"] = "Withering Presence made first, on each of its opponents, not itself; it starts the fight, never added by a death",
        ["GremlinMerc: PowerCmd.Apply"] = "Thievery made first, one for each player; it starts the fight, never added by a death",
        ["Rocket: PowerCmd.Apply<SurroundedPower>"] = "Surrounded on its opponents, not itself; it starts the fight, never added by a death",
        ["ToughEgg: PowerCmd.Apply<HatchPower>"] = "Hatch on a condition (not hatched yet), its amount by whose turn it is; eggs join from Ovicopter's move (a summon the enemy turn doesn't follow yet)",
    };
}
