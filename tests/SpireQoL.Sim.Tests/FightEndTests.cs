using Xunit;
using static SpireQoL.Sim.Tests.ScriptBuilder;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// The fight's end inside a turn (decision #301): once no primary enemy is alive and nothing holds the end back (CombatManager.IsCombatEnding),
/// a game command with a guard at its start returns there, its combat hooks reach no one, a card's later plays don't happen (OnPlayWrapper's loop
/// breaks) and no end of turn follows. A command with no guard at its start goes on as the game's does (decision #469: a damage, a player's heal, a
/// summon, a kill).
/// </summary>
public class FightEndTests
{
    private static SimState WithBurn(SimState state)
    {
        state.You.TurnEndCards.Add(new TurnEndCard(CardId.Burn.Name, "Burn", Amount: 2) { Source = new SimCard(CardId.Burn.Name, SimCardType.Status) });
        return state;
    }

    [Fact]
    public void NoEndOfTurnFollowsAPlayThatWinsTheFight()
    {
        // Plating's block and a Burn's damage come as your turn ends: after a play that kills the last enemy there is none.
        var won = WithBurn(new SimState { Enemies = { Enemy(id: 0, hp: 5) } });
        won.You.Plating = 4;
        var after = Assert.Single(SimEngine.Run(won, Play(Card("Strike"), target: 0, plays: 1, Attack(baseDamage: 6))).Branches);
        Assert.Equal(0, after.Taken);
        Assert.Equal(0, after.BlockAtEnemyTurn);
        // With an enemy left, the turn ends as before: 4 block, the Burn's 2 into it.
        var goesOn = WithBurn(new SimState { Enemies = { Enemy(id: 0, hp: 5), Enemy(id: 1, hp: 30) } });
        goesOn.You.Plating = 4;
        var later = Assert.Single(SimEngine.Run(goesOn, Play(Card("Strike"), target: 0, plays: 1, Attack(baseDamage: 6))).Branches);
        Assert.Equal(2, later.BlockAtEnemyTurn);
    }

    [Fact]
    public void ADrawThatWinsTheFightIsTheLast()
    {
        // Speedster's damage on the first card drawn kills the last enemy: CardPileCmd.DrawInternal's loop breaks there (CombatManager.IsOverOrEnding).
        var state = new SimState { Enemies = { Enemy(id: 0, hp: 5) } };
        state.You.Powers = state.You.Powers.With(PowerId.Speedster, amount: 6);
        state.You.HandCount = 2;
        state.You.Draw = new SimDrawPile { Rest = { new SimDrawGroup(new SimDrawCard("plain"), Count: 5) } };
        var after = Assert.Single(After(state, Play(Card("Skim", SimCardType.Skill), target: Who.None, plays: 1, new CardEventAction(CardEvent.Drawn, Count: 3))));
        Assert.False(after.Enemies[0].Alive);
        Assert.Equal((3, 4), (after.You.HandCount, after.You.Draw!.Count));
    }

    [Fact]
    public void AReplaysLaterPlaysDontHappenOnceTheFightIsWon()
    {
        // Played twice, each play 6 damage then 3 block: the first kills the last enemy, so its block (CreatureCmd.GainBlock returns once the
        // fight is ending) and the second play never come.
        var state = new SimState { Enemies = { Enemy(id: 0, hp: 5) } };
        var after = Assert.Single(SimEngine.Run(state, Play(Card("Strike"), target: 0, plays: 2,
            Attack(baseDamage: 6), new GainBlockAction(Times: 1, Base: 3, SimProps.Move) { Fixed = true })).Branches);
        Assert.Equal(0, after.BlockAtEnemyTurn);
        // While another enemy keeps the fight going, both plays block.
        var twoEnemies = new SimState { Enemies = { Enemy(id: 0, hp: 5), Enemy(id: 1, hp: 30) } };
        var both = Assert.Single(SimEngine.Run(twoEnemies, Play(Card("Strike"), target: 0, plays: 2,
            Attack(baseDamage: 6), new GainBlockAction(Times: 1, Base: 3, SimProps.Move) { Fixed = true })).Branches);
        Assert.Equal(6, both.BlockAtEnemyTurn);
    }

    /// <summary>
    /// Right Hand Hand comes back to your hand after a play of 2 energy or more (its AfterCardPlayedLate: CardPileCmd.Add to your hand). Hook.
    /// AfterCardPlayed still reaches it once the play has won the fight, but CardPileCmd.Add returns at its start then (IsOverOrEnding): the
    /// card stays in your discard pile (2.0.0's audit: Squeeze killing the last Wriggler). Its hook read from its code (decision #549).
    /// </summary>
    [Fact]
    public void ACardBroughtBackToYourHandStaysOutOnceThePlayWinsTheFight()
    {
        static SimState After(params SimEnemy[] enemies)
        {
            var state = new SimState();
            state.Enemies.AddRange(enemies);
            state.You.HandCount = 5;
            state.You.Cards = state.You.Cards.With(CardId.RightHandHand, amount: 1);
            state.You.Draw = new SimDrawPile { Discard = { new SimDrawGroup(new SimDrawCard(CardId.RightHandHand.Name) { Listens = CardId.RightHandHand.Name }, Count: 1) } };
            var play = new SimPlay { Name = "Squeeze", IsAttack = true, HandCard = 7, HandDelta = -1, TargetId = 0,
                Card = new SimCardPlay(new SimCard("Squeeze", SimCardType.Attack) { Energy = 2 }, Who.You, Target: 0, PlayIndex: 0, PlayCount: 1, AutoPlay: false) };
            play.Body.Add(Attack(baseDamage: 30));
            SimEngine.ApplyPlayTo(state, play, out var branches, out _);
            return Assert.Single(branches);
        }
        var won = After(Enemy(id: 0, hp: 19));
        Assert.Equal(4, won.You.HandCount);
        Assert.Contains(won.You.Draw!.Discard, group => group.Card.Listens == CardId.RightHandHand.Name);
        Assert.False(won.Fired.Has(SimKeys.Returned(CardId.RightHandHand.Name)));
        // With another enemy left, it comes back: the hand is as it was.
        var goesOn = After(Enemy(id: 0, hp: 19), Enemy(id: 1, hp: 30));
        Assert.Equal(5, goesOn.You.HandCount);
        Assert.DoesNotContain(goesOn.You.Draw!.Discard, group => group.Card.Listens == CardId.RightHandHand.Name);
        Assert.True(goesOn.Fired.Has(SimKeys.Returned(CardId.RightHandHand.Name)));
    }

    /// <summary>
    /// The Test Subject dead and waiting to respawn: its Adaptable stays on it in the fight and answers ShouldStopCombatFromEnding, so the fight goes
    /// on with no enemy alive and your plays do what they do (2.0.1's audit: Cleanse, Delay and Invoke after Squeeze killed it were predicted to do
    /// nothing, as in a fight that had ended).
    /// </summary>
    [Fact]
    public void ADeadEnemyHoldingTheFightOpenLetsYourPlaysRun()
    {
        static int BlockAfter(bool held)
        {
            var state = new SimState { Enemies = { Enemy(id: 0, hp: 0) }, HeldOpenByTheDead = held };
            var after = Assert.Single(SimEngine.Run(state, Play(Card("Delay", SimCardType.Skill), target: Who.None, plays: 1,
                new GainBlockAction(Times: 1, Base: 13, SimProps.Move) { Fixed = true })).Branches);
            return after.BlockAtEnemyTurn;
        }
        Assert.Equal(13, BlockAfter(held: true));
        Assert.Equal(0, BlockAfter(held: false));
    }

    [Fact]
    public void AKillAtTheTurnsEndStopsWhatsLeftOfIt()
    {
        // A Lightning orb's passive kills the last enemy at your turn's end: the Burn in your hand, which acts after the orbs, never hits.
        var state = WithBurn(new SimState { Enemies = { Enemy(id: 0, hp: 3) } });
        state.You.OrbCapacity = 1;
        state.You.Orbs.Add(new SimOrb { Kind = OrbKind.Lightning, Passive = 3, Evoke = 8 });
        var outcome = SimEngine.Run(state);
        Assert.True(outcome.DeadInAll(enemyId: 0));
        Assert.Equal(0, outcome.TakenMax);
    }

    /// <summary>
    /// Mighty Wings gives you 2 Strength for each powered hit that takes 30 or more off its target (its AfterDamageGiven: PowerCmd.Apply, which
    /// returns once the fight is ending; DamageResult.TotalDamage leaves the overkill out). An attack on every enemy that kills them all is ending
    /// the fight as its results loop tells its hooks (CombatManager.IsEnding asks the enemies' HP, not their kills), so no Strength comes; with a
    /// third enemy left alive, the first's and the third's hits give 2 each.
    /// </summary>
    [Fact]
    public void AnAttackOnEveryEnemyThatKillsThemAllEndsTheFightBeforeItsHooksAct()
    {
        static int StrengthAfter(params SimEnemy[] enemies)
        {
            var state = new SimState();
            state.Enemies.AddRange(enemies);
            state.You.Relics = state.You.Relics.With(RelicId.MightyWings, 0);
            var after = Assert.Single(SimEngine.Run(state, Play(Card("Cleave"), target: Who.None, plays: 1, Attack(baseDamage: 30, mode: SimPlay.Target.All))).Branches);
            Assert.Null(after.Unmodelled);
            return after.You.Powers[PowerId.Strength];
        }
        Assert.Equal(0, StrengthAfter(Enemy(id: 0, hp: 30), Enemy(id: 1, hp: 20)));
        Assert.Equal(4, StrengthAfter(Enemy(id: 0, hp: 30), Enemy(id: 1, hp: 20), Enemy(id: 2, hp: 50)));
    }

    /// <summary>
    /// A dead enemy keeps its powers until CreatureCmd.Kill takes them, after the damage that killed it is over, and CombatState.IterateHookListeners
    /// still lists them: an Infested Phrog Parasite at 0 HP holds the fight open (InfestedPower.ShouldStopCombatFromEnding) while its killing hit's
    /// hooks run, so Mighty Wings' Strength lands, for one hit on it as for an attack on every enemy.
    /// </summary>
    [Fact]
    public void ADeadEnemysPowersHoldTheFightOpenUntilItsKill()
    {
        static SimState Board()
        {
            var state = new SimState();
            state.Enemies.Add(new SimEnemy { Id = 0, Name = "Phrog Parasite", Hp = 30, Powers = PowerSet.Empty.With(PowerId.Infested, amount: 1) });
            state.You.Relics = state.You.Relics.With(RelicId.MightyWings, 0);
            return state;
        }
        foreach (var mode in new[] { SimPlay.Target.Single, SimPlay.Target.All })
        {
            var outcome = SimEngine.Run(Board(), Play(Card("Strike"), target: 0, plays: 1, Attack(baseDamage: 30, mode: mode)));
            Assert.All(outcome.Branches, after =>
            {
                Assert.False(after.Enemy(id: 0)!.Alive);
                Assert.Equal(2, after.You.Powers[PowerId.Strength]);
            });
        }
    }

    /// <summary>
    /// The dead enemy's powers are still on it, and it still in the fight, while its own death's AfterDeath runs (CreatureCmd.Kill: Hook.AfterDeath
    /// before CombatManager.RemoveCreature and Creature.RemoveAllPowersAfterDeath), and the listeners come in the fight's order, your relics before
    /// the enemies' powers (CombatState.IterateHookListeners): Gremlin Horn's AfterDeath, before Infested's brings the Wrigglers in, finds the fight
    /// held open by Infested (ShouldStopCombatFromEnding), so its energy and draw come (PlayerCmd.GainEnergy and CardPileCmd.Draw return only as
    /// the fight ends). Issues #626 to #628's board (a Shiv killing the Phrog Parasite at 8 HP, your No Draw and Envenom on): 1 energy, the draw
    /// stopped by No Draw, which shows its tab; Envenom's Poison lands on the dead Parasite, a power the play changed.
    /// </summary>
    [Fact]
    public void AnInfestedEnemysDeathHoldsTheFightOpenForTheHooksBeforeItsOwn()
    {
        static SimState Board(bool noDraw)
        {
            var parasite = new SimEnemy
            {
                Id = 0, Name = "Phrog Parasite", Monster = "PhrogParasite", Hp = 8, MaxHp = 66, Hits = { 3, 3, 3, 3 }, IntendsToAttack = true,
                Powers = PowerSet.Empty.With(PowerId.Infested, amount: 4).With(PowerId.Poison, amount: 4),
                Spawns = Enumerable.Range(0, 4).Select(_ => new SimSpawn("Wriggler", new[] { 18, 19, 20, 21, 22 })
                    { Source = PowerId.Infested, Monster = "Wriggler", UniqueFromEarlier = true }).ToList(),
            };
            var state = new SimState { TurnNumber = 4, Enemies = { parasite } };
            state.You.Hp = 32;
            state.You.MaxHp = 70;
            state.You.HandCount = 1;
            state.You.Draw = new SimDrawPile { Rest = { new SimDrawGroup(new SimDrawCard("plain"), Count: 1) } };
            state.You.Relics = state.You.Relics.With(RelicId.GremlinHorn, 0);
            state.Vars[$"{Who.You}:{RelicId.GremlinHorn}:Energy"] = 1;
            state.Vars[$"{Who.You}:{RelicId.GremlinHorn}:Cards"] = 1;
            state.You.Powers = state.You.Powers.With(PowerId.Envenom, amount: 2);
            if (noDraw) state.You.Powers = state.You.Powers.With(PowerId.NoDraw, amount: 1);
            return state;
        }
        var shiv = new SimCard(CardId.Shiv.Name, SimCardType.Attack) { ExhaustsSelf = true };
        var play = new SimPlay
        {
            Name = CardId.Shiv.Name, IsAttack = true, HandCard = 7, HandDelta = -1, TargetId = 0,
            Card = new SimCardPlay(shiv, Who.You, Target: 0, PlayIndex: 0, PlayCount: 1, AutoPlay: false),
            Body = { Attack(baseDamage: 8) with { TargetId = 0 } },
            After = { new CardEventAction(CardEvent.Exhausted, Count: 1) { Card = shiv } },
        };
        var stopped = SimEngine.Run(Board(noDraw: true), play);
        Assert.All(stopped.Branches, after =>
        {
            Assert.False(after.Enemy(id: 0)!.Alive);
            Assert.Equal(4, after.Enemies.Count(enemy => enemy.Alive));
            Assert.Equal(1, after.You.Energy);
            Assert.True(after.Fired.Has(PowerId.NoDraw.Name));
            Assert.Equal(0, after.You.Drawn);
        });
        Assert.Contains(PowerId.Poison.Name, stopped.PlayPowersChanged);
        var tabs = new CardTabs { Chances = true, ProcNumbers = true };
        tabs.Add(new[] { new TabSource(PowerId.NoDraw.Name, PowerId.NoDraw.Name, Owner: null, OutcomePass: 2) }, Board(noDraw: true),
            SimEngine.Run(Board(noDraw: true)), new[] { stopped });
        Assert.True(tabs.Tabs.ContainsKey("proc:" + PowerId.NoDraw.Name));
        // Without No Draw, the horn's draw takes the card left in your draw pile.
        Assert.All(SimEngine.Run(Board(noDraw: false), play).Branches, after =>
        {
            Assert.Equal(1, after.You.Energy);
            Assert.Equal(1, after.You.Drawn);
        });
    }

    /// <summary>
    /// A death inside another's AfterDeath (decision #828, nested), as the game has it: Gremlin Horn's draw on the Phrog Parasite's death sets off your
    /// Speedster, whose damage to every enemy kills the last other one (CreatureCmd.Damage inside Hook.AfterDeath: its own CreatureCmd.Kill runs there).
    /// The Parasite's death is still being told (its Infested still on it), so it holds the fight open through the nested death's AfterDeath: the horn's
    /// energy and draw come for that death too (its Speedster hit reaching no one), and only then does Infested bring its Wrigglers in, untouched. The
    /// simulator tells what a death raised in the order it was raised, each with what it sets off before the next (DrainPending, decision #835), the
    /// Parasite's death held open until its Wrigglers join: exact, both deaths told with the energy and draws the game gives, the Wrigglers at the HP
    /// they joined with.
    /// </summary>
    [Fact]
    public void ADeathInsideAnotherDeathsAfterDeathIsToldBeforeTheCreaturesTheFirstAdds()
    {
        var play = ShivOnTheParasite(SimPlay.Target.Single);
        var after = Assert.Single(SimEngine.Run(InfestedBoardWithAnotherEnemy(), play).Branches);
        Assert.Null(after.Unmodelled);
        Assert.False(after.Enemy(id: 0)!.Alive);
        Assert.False(after.Enemy(id: 1)!.Alive);
        // The horn on each death, the second told while the first still holds the fight open: two energy, two cards drawn.
        Assert.Equal(2, after.You.Energy);
        Assert.Equal(2, after.You.Drawn);
        // Speedster's hit on the first draw kills the other enemy; on the second it reaches no one: the Wrigglers aren't there yet.
        Assert.Equal(1, after.Fired[PowerId.Speedster.Name]);
        // Infested told last: its four Wrigglers join untouched, and neither death is still being told.
        Assert.Equal(4, after.Enemies.Count(enemy => enemy.Alive));
        Assert.Equal(new[] { 18, 19, 20, 21 }, JoinedHps(after));
        Assert.All(after.Enemies, enemy => Assert.False(enemy.DeathBeingTold));
        AssertWithoutSpeedsterTheyJoinUntouched(play);
    }

    /// <summary>
    /// Two deaths in one hit are told in turn (CreatureCmd.Kill of its list, each death's Hook.AfterDeath whole before the next), what each raised in
    /// its place (decision #835): the Phrog Parasite's first, Gremlin Horn's draw setting off Speedster with no enemy left to hit, then Infested's
    /// Wrigglers join; then the other enemy's, whose horn draw's Speedster hits each Wriggler once. The two draws aren't one: the Wrigglers raised
    /// between them keep them apart.
    /// </summary>
    [Fact]
    public void TwoDeathsInOneHitTellWhatEachRaisedInTurnAroundTheCreaturesTheFirstAdds()
    {
        var play = ShivOnTheParasite(SimPlay.Target.All);
        var after = Assert.Single(SimEngine.Run(InfestedBoardWithAnotherEnemy(), play).Branches);
        Assert.Null(after.Unmodelled);
        Assert.False(after.Enemy(id: 0)!.Alive);
        Assert.False(after.Enemy(id: 1)!.Alive);
        Assert.Equal(2, after.You.Energy);
        Assert.Equal(2, after.You.Drawn);
        Assert.Equal(new[] { 17, 18, 19, 20 }, JoinedHps(after));
        Assert.Equal(1, after.Fired[PowerId.Speedster.Name]);
        Assert.All(after.Enemies, enemy => Assert.False(enemy.DeathBeingTold));
        AssertWithoutSpeedsterTheyJoinUntouched(play);
    }

    /// <summary>
    /// A main enemy's death kills the enemies left when every one is a Minion, asked once its AfterDeath is over (CreatureCmd.Kill: its teammates
    /// listed after Hook.AfterDeath): the creatures its own death adds are among them by then, so the Phrog Parasite's Minion ally stays, beside its
    /// Wrigglers (decision #835). With no creatures to add, the Minion dies with it.
    /// </summary>
    [Fact]
    public void AMainEnemysDeathThatAddsCreaturesLeavesItsMinionsWithThem()
    {
        static SimState Board(bool infested)
        {
            var state = InfestedBoardWithAnotherEnemy();
            state.You.Powers = PowerSet.Empty;
            state.You.Relics = RelicSet.Empty;
            var minion = Enemy(id: 1, hp: 30);
            minion.Powers = minion.Powers.With(PowerId.Minion, amount: 1);
            state.Enemies[1] = minion;
            if (!infested) state.Enemies[0].Powers = PowerSet.Empty;
            return state;
        }
        var stays = Assert.Single(SimEngine.Run(Board(infested: true), ShivOnTheParasite(SimPlay.Target.Single)).Branches);
        Assert.Null(stays.Unmodelled);
        Assert.True(stays.Enemy(id: 1)!.Alive);
        Assert.Equal(new[] { 18, 19, 20, 21 }, JoinedHps(stays));
        var dies = Assert.Single(SimEngine.Run(Board(infested: false), ShivOnTheParasite(SimPlay.Target.Single)).Branches);
        Assert.False(dies.Enemy(id: 1)!.Alive);
    }

    /// <summary>The Phrog Parasite at 8 HP (its Infested's Wrigglers at 18 to 21) and another enemy at 1, you with Gremlin Horn and Speedster.</summary>
    private static SimState InfestedBoardWithAnotherEnemy()
    {
        var parasite = new SimEnemy
        {
            Id = 0, Name = "Phrog Parasite", Monster = "PhrogParasite", Hp = 8, MaxHp = 66, Hits = { 3 }, IntendsToAttack = true,
            Powers = PowerSet.Empty.With(PowerId.Infested, amount: 4),
            Spawns = Enumerable.Range(18, 4).Select(hp => new SimSpawn("Wriggler", new[] { hp }) { Source = PowerId.Infested, Monster = "Wriggler", UniqueFromEarlier = true }).ToList(),
        };
        var state = new SimState { TurnNumber = 4, Enemies = { parasite, Enemy(id: 1, hp: 1) } };
        state.You.Hp = 32;
        state.You.MaxHp = 70;
        state.You.HandCount = 1;
        state.You.Draw = new SimDrawPile { Rest = { new SimDrawGroup(new SimDrawCard("plain"), Count: 2) } };
        state.You.Relics = state.You.Relics.With(RelicId.GremlinHorn, 0);
        state.Vars[$"{Who.You}:{RelicId.GremlinHorn}:Energy"] = 1;
        state.Vars[$"{Who.You}:{RelicId.GremlinHorn}:Cards"] = 1;
        state.You.Powers = state.You.Powers.With(PowerId.Speedster, amount: 1);
        return state;
    }

    /// <summary>A Shiv's 8 damage at the Parasite, or at every enemy, exhausting itself.</summary>
    private static SimPlay ShivOnTheParasite(SimPlay.Target mode)
    {
        var shiv = new SimCard(CardId.Shiv.Name, SimCardType.Attack) { ExhaustsSelf = true };
        return new SimPlay
        {
            Name = CardId.Shiv.Name, IsAttack = true, HandCard = 7, HandDelta = -1, TargetId = 0,
            Card = new SimCardPlay(shiv, Who.You, Target: 0, PlayIndex: 0, PlayCount: 1, AutoPlay: false),
            Body = { Attack(baseDamage: 8, mode: mode) with { TargetId = 0 } },
            After = { new CardEventAction(CardEvent.Exhausted, Count: 1) { Card = shiv } },
        };
    }

    private static int[] JoinedHps(SimState state) => state.Enemies.Where(enemy => enemy.AddedBy != null).Select(enemy => enemy.Hp).Order().ToArray();

    /// <summary>Without Speedster nothing the horn sets off reaches the Wrigglers: they join untouched, and the outcome is exact.</summary>
    private static void AssertWithoutSpeedsterTheyJoinUntouched(SimPlay play)
    {
        var withoutSpeedster = InfestedBoardWithAnotherEnemy();
        withoutSpeedster.You.Powers = withoutSpeedster.You.Powers.Without(PowerId.Speedster);
        var exact = Assert.Single(SimEngine.Run(withoutSpeedster, play).Branches);
        Assert.Null(exact.Unmodelled);
        Assert.Equal(new[] { 18, 19, 20, 21 }, JoinedHps(exact));
    }

    /// <summary>
    /// OstyCmd.Summon has no guard of its own: once the fight is ending, Hook.ModifySummonAmount reaches no one, and with Osty alive
    /// CreatureCmd.GainMaxHp raises his max HP while its Heal returns (CreatureCmd.Heal: IsEnding and not a player); the fight's log still has the
    /// summon (CombatHistory.Summoned), and Hook.AfterSummon reaches no one. A dead Osty is set to the amount's max HP and stays at 0 (the heal
    /// returns), and a player with no Osty gets one at 0 HP without Die For You (PowerCmd.Apply returns).
    /// </summary>
    [Fact]
    public void ASummonAsTheFightEndsRaisesOstysMaxHpAndNothingElse()
    {
        var summoned = new HistoryQuery(HistoryKind.Summoned, HistoryScope.ThisTurn, HistoryWhose.Owner);
        static SimScript KillThenSummon() => Play(Card("Reap"), target: 0, plays: 1, Attack(baseDamage: 10), new SummonAction(Amount: 4));
        SimState Board(int ostyHp, bool hasOsty = true)
        {
            var state = new SimState { Enemies = { Enemy(id: 0, hp: 5) }, History = new[] { summoned } };
            if (hasOsty)
            {
                state.You.WithOsty(hp: ostyHp);
                state.You.OstyMaxHp = 10;
            }
            else state.You.OstyShields = false;
            return state;
        }
        var alive = Assert.Single(After(Board(ostyHp: 3), KillThenSummon()));
        Assert.Equal(14, alive.You.OstyMaxHp);
        Assert.Equal(3, alive.You.OstyHp);
        Assert.Equal(1, SimEngine.HistoryCount(alive, Who.You, summoned));
        var dead = Assert.Single(After(Board(ostyHp: 0), KillThenSummon()));
        Assert.Equal(4, dead.You.OstyMaxHp);
        Assert.Equal(0, dead.You.OstyHp);
        var none = Assert.Single(After(Board(ostyHp: 0, hasOsty: false), KillThenSummon()));
        Assert.True(none.You.OstyShields);
        Assert.Equal(4, none.You.OstyMaxHp);
        Assert.Equal(0, none.You.OstyHp);
        Assert.False(none.You.OstyPowers.Has(PowerId.DieForYou));
        // With another enemy left, the summon is whole: max HP and the heal.
        var goesOn = Board(ostyHp: 3);
        goesOn.Enemies.Add(Bystander(id: 1));
        var whole = Assert.Single(After(goesOn, KillThenSummon()));
        Assert.Equal(7, whole.You.OstyHp);
    }

    /// <summary>
    /// CreatureCmd.Heal returns once the fight is ending only for a creature that isn't a player (IsEnding and not IsPlayer), and GainMaxHp has no
    /// guard of its own (SetMaxHp, then that Heal): a player's max HP and heal still come after the play's kill of the last enemy (Feed's Fatal),
    /// Osty's heal doesn't.
    /// </summary>
    [Fact]
    public void APlayersHealAndMaxHpStillComeAsTheFightEnds()
    {
        SimState Board()
        {
            var state = new SimState { Enemies = { Enemy(id: 0, hp: 5) } };
            state.You.Hp = 30;
            state.You.MaxHp = 70;
            state.You.WithOsty(hp: 2);
            state.You.OstyMaxHp = 10;
            return state;
        }
        var fed = Assert.Single(After(Board(), Play(Card("Feed"), target: 0, plays: 1, Attack(baseDamage: 10), new GainMaxHpAction(Amount: 3))));
        Assert.Equal(73, fed.You.MaxHp);
        Assert.Equal(33, fed.You.Hp);
        var healed = Assert.Single(After(Board(), Play(Card("Mend"), target: 0, plays: 1, Attack(baseDamage: 10),
            new HealAction(Amount: 5), new HealAction(Amount: 5) { Osty = true })));
        Assert.Equal(35, healed.You.Hp);
        Assert.Equal(2, healed.You.OstyHp);
    }

    /// <summary>
    /// CreatureCmd.Damage has no guard of its own: a damage after the play's kill of the last enemy still lands (an HP cost after the attack), and
    /// only its entry in the fight's log is left out (CombatHistory.DamageReceived is logged while the fight is in progress and not ending).
    /// </summary>
    [Fact]
    public void DamageAsTheFightEndsLandsUnlogged()
    {
        var hurt = new HistoryQuery(HistoryKind.DamageReceived, HistoryScope.ThisTurn, HistoryWhose.Owner);
        SimState Board(bool another)
        {
            var state = new SimState { Enemies = { Enemy(id: 0, hp: 5) }, History = new[] { hurt } };
            if (another) state.Enemies.Add(Bystander(id: 1));
            state.You.Hp = 30;
            return state;
        }
        static SimScript KillThenPay() => Play(Card("Recklessness"), target: 0, plays: 1, Attack(baseDamage: 10), new LoseHpAction(Amount: 4));
        var ended = Assert.Single(After(Board(another: false), KillThenPay()));
        Assert.Equal(26, ended.You.Hp);
        Assert.Equal(0, SimEngine.HistoryCount(ended, Who.You, hurt));
        var goesOn = Assert.Single(After(Board(another: true), KillThenPay()));
        Assert.Equal(26, goesOn.You.Hp);
        Assert.Equal(1, SimEngine.HistoryCount(goesOn, Who.You, hurt));
    }

    /// <summary>
    /// CardPileCmd.AddGeneratedCardsToCombat logs the card made (CombatHistory.CardGenerated) before CardPileCmd.Add returns once the fight is ending
    /// (both branches): a card the play makes after its kill of the last enemy joins no pile and nothing hears it, but the fight's log and the play's
    /// count of cards made have it (Collision Course's Debris after its killing hit).
    /// </summary>
    [Fact]
    public void ACardMadeAsTheFightEndsIsLoggedAndJoinsNothing()
    {
        var made = new HistoryQuery(HistoryKind.CardGenerated, HistoryScope.ThisTurn, HistoryWhose.Owner);
        SimState Board(bool another)
        {
            var state = new SimState { Enemies = { Enemy(id: 0, hp: 5) }, History = new[] { made } };
            if (another) state.Enemies.Add(Bystander(id: 1));
            state.You.HandCount = 4;
            return state;
        }
        static SimScript KillThenMake() => Play(Card("CollisionCourse"), target: 0, plays: 1, Attack(baseDamage: 10),
            new CardEventAction(CardEvent.Generated, Count: 1) { JoinsHand = true, Card = new SimCard("Debris", SimCardType.Status), LoggedAsTheFightEnds = true });
        var ended = Assert.Single(After(Board(another: false), KillThenMake()));
        Assert.Equal(4, ended.You.HandCount);
        Assert.Equal(1, SimEngine.HistoryCount(ended, Who.You, made));
        Assert.Equal(1, ended.Fired[SimKeys.PlayEvent(CardEvent.Generated)]);
        var goesOn = Assert.Single(After(Board(another: true), KillThenMake()));
        Assert.Equal(5, goesOn.You.HandCount);
        Assert.Equal(1, SimEngine.HistoryCount(goesOn, Who.You, made));
        Assert.Equal(1, goesOn.Fired[SimKeys.PlayEvent(CardEvent.Generated)]);
    }

    /// <summary>
    /// The same for a card a read model makes as the fight ends (Hook.AfterCardPlayed reaches every listener then): Music Box's copy of the Attack
    /// that killed the last enemy is logged as made and joins no hand (its copy would exhaust as the turn ends), and its tab doesn't show.
    /// </summary>
    [Fact]
    public void ACardAReadModelMakesAsTheFightEndsIsLoggedAndJoinsNothing()
    {
        var made = new HistoryQuery(HistoryKind.CardGenerated, HistoryScope.ThisTurn, HistoryWhose.Owner);
        var state = new SimState { Enemies = { Enemy(id: 0, hp: 5) }, History = new[] { made } };
        state.You.HandCount = 4;
        state.You.Relics = state.You.Relics.With(RelicId.MusicBox, amount: 0, data: 0);
        var ended = Assert.Single(After(state, Play(Card("StrikeSilent"), target: 0, plays: 1, Attack(baseDamage: 10))));
        Assert.Equal(4, ended.You.HandCount);
        Assert.Equal(0, ended.You.Fading);
        Assert.Equal(1, SimEngine.HistoryCount(ended, Who.You, made));
        Assert.Equal(1, ended.Fired[SimKeys.PlayEvent(CardEvent.Generated)]);
        Assert.False(ended.Fired.Has(RelicId.MusicBox.Name));
    }

    /// <summary>CreatureCmd.Kill has no guard of its own: Osty killed after the play's kill of the last enemy dies (Bone Shards' winning hit).</summary>
    [Fact]
    public void OstyKilledAsTheFightEndsDies()
    {
        var state = new SimState { Enemies = { Enemy(id: 0, hp: 5) } };
        state.You.WithOsty(hp: 6);
        var after = Assert.Single(After(state, Play(Card("BoneShards", SimCardType.Skill), target: 0, plays: 1, Attack(baseDamage: 10), new KillOstyAction())));
        Assert.Equal(0, after.You.OstyHp);
    }

    [Fact]
    public void AnArrowLetGoAfterExplosiveArrowsWonTheFightGivesNoYah()
    {
        // Issue #535's board: Twin Shot+ kills its target (10 HP, Hard to Kill 9: 9 then 1); ArrowCmd.ShootArrowAtTarget then adds the arrow
        // and tells AfterArrowImpaled, whose Explosive Arrows 11 kills the last enemy (3 HP), so the fight is ending as the arrow is let go from the dead
        // target (DislodgeArrow): Hook.AfterArrowDislodged reaches no one (IterateCombatHookListeners), and Yah gives no energy.
        var state = new SimState { Enemies = { Enemy(id: 0, hp: 3), Enemy(id: 1, hp: 10) } };
        foreach (var enemy in state.Enemies) enemy.Powers = enemy.Powers.With(PowerId.HardToKill, amount: 9);
        state.You.Hp = 8;
        state.You.Energy = 2;
        state.You.Arrows = 1;
        state.You.Powers = state.You.Powers.With(PowerId.Yah, amount: 2).With(PowerId.ExplosiveArrows, amount: 11);
        var shot = Play(Card("TwinShot"), target: 1, plays: 1, new ShootAction(), Attack(baseDamage: 9, hits: 2, props: SimProps.Move | SimProps.FromArrow), new ImpaleAction());
        var won = Assert.Single(After(state, shot));
        Assert.True(state.Enemies.All(enemy => !won.Enemy(enemy.Id)!.Alive));
        Assert.Equal(2, won.You.Energy);
        Assert.False(won.Fired.Has(PowerId.Yah.Name));
        // With the 3-HP enemy at 30, the fight goes on: the arrow let go from the dead target gives Yah's 2.
        var goesOn = new SimState { Enemies = { Enemy(id: 0, hp: 30), Enemy(id: 1, hp: 10) } };
        foreach (var enemy in goesOn.Enemies) enemy.Powers = enemy.Powers.With(PowerId.HardToKill, amount: 9);
        goesOn.You.Hp = 8;
        goesOn.You.Energy = 2;
        goesOn.You.Arrows = 1;
        goesOn.You.Powers = goesOn.You.Powers.With(PowerId.Yah, amount: 2).With(PowerId.ExplosiveArrows, amount: 11);
        Assert.Equal(4, Assert.Single(After(goesOn, shot)).You.Energy);
    }

    [Fact]
    public void ABoardWithNoEnemyIsNoFightThatEnded()
    {
        // The simulator's tests of a player alone: no enemy at all is a fight that never began, not one that's over.
        var state = new SimState();
        state.You.Block = 5;
        var after = Assert.Single(SimEngine.Run(state, Play(Card("Entrench", SimCardType.Skill), target: Who.None, plays: 1,
            new GainBlockAction(Times: 1, Base: 0, SimProps.Unpowered | SimProps.Move) { BaseFrom = SimBlockBase.OwnBlock })).Branches);
        Assert.Equal(10, after.You.Block);
    }
}
