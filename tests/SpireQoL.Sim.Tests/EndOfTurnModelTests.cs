using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// The end of your side's turn as models (Sim/Models/EndOfTurnModels.cs, decompile v0.113.1): Hook.BeforeSideTurnEnd's passes in
/// listener order (players in player order), each player's DoTurnEnd, then Hook.AfterSideTurnEnd.
/// </summary>
public class EndOfTurnModelTests
{
    private static SimEnemy Attacker(int id, int hp, int hit = 0) => new() { Id = id, Name = $"E{id}", Hp = hp, Hits = hit > 0 ? new() { hit } : new() };

    [Fact]
    public void EtherealExhaustsSetOffEveryExhaustModelAndTheirChains()
    {
        // Two Ethereal cards exhaust: Feel No Pain blocks for each, Dark Embrace draws for each, and each draw sets off Speedster.
        var state = new SimState { Enemies = { Attacker(id: 0, hp: 50, hit: 10) } };
        state.You.Fading = 2;
        state.You.Powers = state.You.Powers.With(PowerId.FeelNoPain, amount: 3).With(PowerId.DarkEmbrace, amount: 1).With(PowerId.Speedster, amount: 2);
        var outcome = SimEngine.Run(state);
        Assert.Equal(4, outcome.TakenMax);
        Assert.All(outcome.Branches, branch => Assert.Equal(46, branch.Enemy(id: 0)!.HpAtTurnEnd));
    }

    [Fact]
    public void DarkEmbracesEtherealDrawsComeAfterTheHandActs()
    {
        // DarkEmbracePower.AfterCardExhausted: an Ethereal card exhausted as the turn ends (causedByEthereal) only counts (its etherealCount); its
        // AfterSideTurnEnd draws Amount × the count, after the cards in hand acted (DoTurnEnd): a Burn it draws doesn't burn you this turn.
        var state = new SimState { Enemies = { Attacker(id: 0, hp: 50) } };
        state.You.Hp = 50;
        state.You.MaxHp = 80;
        state.You.HandCount = 1;
        state.You.Fading = 1;
        state.You.Powers = state.You.Powers.With(PowerId.DarkEmbrace, amount: 1);
        state.You.Draw = new SimDrawPile { Rest = { new SimDrawGroup(new SimDrawCard("Burn") { TurnEnd = new TurnEndCard("Burn", "Burn", Amount: 2) }, Count: 5) } };
        var outcome = SimEngine.Run(state);
        Assert.All(outcome.Branches, branch => Assert.Equal(50, branch.You.Hp));
        Assert.All(outcome.Branches, branch => Assert.Equal(1, branch.You.Drawn));
    }

    [Fact]
    public void TheHandShrinksAsItsCardsLeaveItAtTheTurnsEnd()
    {
        // CombatManager.DoTurnEnd exhausts each Ethereal card (CardCmd.Exhaust takes it out of the hand), and DoTurnEndCards moves each card acting in hand
        // to the play pile before it acts (AddTurnEndCardToPlayPileWithDelay, awaited by ResolveTurnEndCardEffects). A full hand of ten with an Ethereal card
        // and a Burn has room for Dark Embrace's draw at AfterSideTurnEnd: the draw the full hand used to stop.
        var state = new SimState { Enemies = { Attacker(id: 0, hp: 50) } };
        state.You.Hp = 50;
        state.You.MaxHp = 80;
        state.You.HandCount = 10;
        state.You.Fading = 1;
        state.You.TurnEndCards.Add(new TurnEndCard("Burn", "Burn", Amount: 2));
        state.You.Powers = state.You.Powers.With(PowerId.DarkEmbrace, amount: 1);
        state.You.Draw = new SimDrawPile { Rest = { new SimDrawGroup(new SimDrawCard("plain"), Count: 5) } };
        var branch = Assert.Single(SimEngine.Run(state).Branches);
        Assert.Equal(1, branch.You.Drawn);
        Assert.Equal(48, branch.You.Hp);
    }

    [Fact]
    public void FiddleStopsDarkEmbracesDrawsAsTheTurnEnds()
    {
        // DarkEmbracePower.AfterSideTurnEnd draws for the Ethereal cards exhausted as the turn ends; CardPileCmd.Draw asks Hook.ShouldDraw first.
        // Fiddle.ShouldDraw stops its owner's draws but the hand draw while their side is the current one (Creature.Side == CurrentSide), which it
        // still is at AfterSideTurnEnd: CombatManager.EndPlayerTurnPhaseTwoInternal runs the hook, then SwitchSides.
        static SimState Ending(bool fiddle)
        {
            var state = new SimState { Enemies = { Attacker(id: 0, hp: 50) } };
            state.You.HandCount = 1;
            state.You.Fading = 1;
            state.You.Powers = state.You.Powers.With(PowerId.DarkEmbrace, amount: 1);
            if (fiddle) state.You.Relics = state.You.Relics.With(RelicId.Fiddle, amount: 0);
            state.You.Draw = new SimDrawPile { Rest = { new SimDrawGroup(new SimDrawCard("plain"), Count: 5) } };
            return state;
        }
        var stopped = Assert.Single(SimEngine.Run(Ending(fiddle: true)).Branches);
        Assert.Equal(0, stopped.You.Drawn);
        Assert.Equal(5, stopped.You.Draw!.Count);
        Assert.Equal(1, Assert.Single(SimEngine.Run(Ending(fiddle: false)).Branches).You.Drawn);
    }

    [Fact]
    public void NoDrawLeavesAsYourTurnEndsInListenerOrder()
    {
        // NoDrawPower.AfterSideTurnEnd: PowerCmd.Remove once its owner takes part, which you do as your side's turn ends (decision #702: read and run).
        // Hook.AfterSideTurnEnd asks its listeners in order: Dark Embrace put on before No Draw draws for the Ethereal card while No Draw is still
        // there (stopped: NoDrawPower.ShouldDraw), one put on after it draws once No Draw is gone. Before, No Draw's removal didn't run and it
        // stopped the draw either way.
        static SimState Ending(bool noDrawFirst)
        {
            var state = new SimState { Enemies = { Attacker(id: 0, hp: 50) } };
            state.You.HandCount = 1;
            state.You.Fading = 1;
            state.You.Powers = noDrawFirst
                ? state.You.Powers.With(PowerId.NoDraw, amount: 1).With(PowerId.DarkEmbrace, amount: 1)
                : state.You.Powers.With(PowerId.DarkEmbrace, amount: 1).With(PowerId.NoDraw, amount: 1);
            state.You.Draw = new SimDrawPile { Rest = { new SimDrawGroup(new SimDrawCard("plain"), Count: 5) } };
            return state;
        }
        var stopped = Assert.Single(SimEngine.Run(Ending(noDrawFirst: false)).Branches);
        Assert.Equal(0, stopped.You.Drawn);
        Assert.False(stopped.You.Powers.Has(PowerId.NoDraw));
        var drawn = Assert.Single(SimEngine.Run(Ending(noDrawFirst: true)).Branches);
        Assert.Equal(1, drawn.You.Drawn);
        Assert.False(drawn.You.Powers.Has(PowerId.NoDraw));
    }

    [Fact]
    public void DrawStoppersAskTheirOwnerAndTheSide()
    {
        // CardPileCmd.DrawInternal asks Hook.ShouldDraw of the player drawing (decision #702). NoDrawPower.ShouldDraw: its owner's draws (player ==
        // Owner.Player), on any side's turn; Fiddle.ShouldDraw: its owner's, while their side is the current one (Creature.Side == CurrentSide):
        // a draw on the enemies' turn goes through. A teammate's draw goes through both.
        static SimState Board(bool noDraw, bool enemiesTurn)
        {
            var state = new SimState { Enemies = { Attacker(id: 0, hp: 50) }, EnemyTurnNow = enemiesTurn };
            state.Teammates.Add(new SimPlayer { Hp = 40, MaxHp = 60 });
            if (noDraw) state.You.Powers = state.You.Powers.With(PowerId.NoDraw, amount: 1);
            else state.You.Relics = state.You.Relics.With(RelicId.Fiddle, amount: 0);
            return state;
        }
        Assert.True(SimEngine.DrawsStopped(Board(noDraw: true, enemiesTurn: false), Who.You));
        Assert.True(SimEngine.DrawsStopped(Board(noDraw: true, enemiesTurn: true), Who.You));
        Assert.False(SimEngine.DrawsStopped(Board(noDraw: true, enemiesTurn: false), Who.Teammate(0)));
        Assert.True(SimEngine.DrawsStopped(Board(noDraw: false, enemiesTurn: false), Who.You));
        Assert.False(SimEngine.DrawsStopped(Board(noDraw: false, enemiesTurn: true), Who.You));
        Assert.False(SimEngine.DrawsStopped(Board(noDraw: false, enemiesTurn: false), Who.Teammate(0)));
    }

    [Fact]
    public void JossPapersEtherealCountJoinsAsTheTurnEnds()
    {
        // JossPaper.AfterCardExhausted: an Ethereal exhaust at the turn's end counts toward EtherealCount; AfterSideTurnEnd adds it to CardsExhausted
        // and draws if the threshold is met, after the hand acted: at 4 of 5, the Ethereal one draws a card, a Burn that doesn't burn you this turn.
        var state = new SimState { Enemies = { Attacker(id: 0, hp: 50) } };
        state.You.Hp = 50;
        state.You.MaxHp = 80;
        state.You.HandCount = 1;
        state.You.Fading = 1;
        state.You.Relics = state.You.Relics.With(RelicId.JossPaper, amount: 4, data: 0);
        if (SimModels.Get(RelicId.JossPaper.Name) is ReadModel joss) state.You.Fields = state.You.Fields.With(joss.FieldKey("CardsExhausted"), 4);
        state.You.Draw = new SimDrawPile { Rest = { new SimDrawGroup(new SimDrawCard("Burn") { TurnEnd = new TurnEndCard("Burn", "Burn", Amount: 2) }, Count: 5) } };
        var outcome = SimEngine.Run(state);
        Assert.All(outcome.Branches, branch => Assert.Equal(50, branch.You.Hp));
        Assert.All(outcome.Branches, branch => Assert.Equal(1, branch.You.Drawn));
    }

    [Fact]
    public void ATeammateBeforeYouActsFirst()
    {
        // Your teammate comes before you in player order: their Screaming Flagon (empty hand) kills E0 before your Obsidian
        // Vice picks its random target, so the Vice can only hit E1: no branch on E0.
        var state = new SimState { Enemies = { Attacker(id: 0, hp: 5, hit: 3), Attacker(id: 1, hp: 30, hit: 3) }, TeammatesBeforeMe = 1 };
        var mate = new SimPlayer { Hp = 30, HandCount = 0 };
        state.Teammates.Add(mate);
        state.WithRelic(Who.Teammate(0), RelicId.ScreamingFlagon, "Damage", value: 5);
        state.You.HandCount = 2;
        state.WithRelic(Who.You, RelicId.ObsidianVice, "Damage", value: 4);
        var outcome = SimEngine.Run(state);
        Assert.True(outcome.DeadInAll(enemyId: 0));
        Assert.All(outcome.Branches, branch => Assert.Equal(17, branch.Enemy(id: 1)!.HpAtTurnEnd)); // 30 - 5 (Flagon hits every enemy) - 8
    }

    [Fact]
    public void TheBombTicksDownUntilItsLastTurn()
    {
        var state = new SimState { Enemies = { Attacker(id: 0, hp: 50) } };
        // Read from its code: one copy (no copies listed), its Damage the canonical 40.
        state.You.Powers = state.You.Powers.With(PowerId.TheBomb, amount: 2);
        var after = Assert.Single(SimEngine.Run(state).Branches);
        Assert.Equal(50, after.Enemy(id: 0)!.Hp);
        Assert.Equal(1, after.You.Powers[PowerId.TheBomb]);
        state.You.Powers = PowerSet.Empty.With(PowerId.TheBomb, amount: 1);
        Assert.Equal(10, Assert.Single(SimEngine.Run(state).Branches).Enemy(id: 0)!.Hp);
    }

    [Fact]
    public void StoneCalendarWaitsForItsTurn()
    {
        // Read from its code: its Damage (52) on the turn its DamageTurn (7) names, the players' turn number this turn (SimState.TurnNumber).
        var state = new SimState { Enemies = { Attacker(id: 0, hp: 70) }, TurnNumber = 6 };
        state.You.Relics = state.You.Relics.With(RelicId.StoneCalendar, amount: 0, data: 0);
        Assert.Equal(70, Assert.Single(SimEngine.Run(state).Branches).Enemy(id: 0)!.Hp);
        state.TurnNumber = 7;
        Assert.Equal(18, Assert.Single(SimEngine.Run(state).Branches).Enemy(id: 0)!.Hp);
        state.TurnNumber = 8;
        Assert.Equal(70, Assert.Single(SimEngine.Run(state).Branches).Enemy(id: 0)!.Hp);
    }

    [Fact]
    public void ConsumingShadowEvokesTheLastOrb()
    {
        var state = new SimState { Enemies = { Attacker(id: 0, hp: 50, hit: 10) } };
        state.You.OrbCapacity = 3;
        state.You.Orbs = new() { new SimOrb { Kind = OrbKind.Dark, Passive = 6, Evoke = 20 }, new SimOrb { Kind = OrbKind.Frost, Passive = 2, Evoke = 5 } };
        state.You.ConsumingShadow = 1;
        var outcome = SimEngine.Run(state);
        // Frost's passive (2) at turn end, then Consuming Shadow evokes it (5): 7 block. Dark's passive stays in it.
        Assert.Equal(3, outcome.TakenMax);
        Assert.All(outcome.Branches, branch => Assert.Equal(OrbKind.Dark, Assert.Single(branch.You.Orbs).Kind));
    }

    [Fact]
    public void ShadowmeldMultipliesTheBlockAsYourTurnEndsThenGoes()
    {
        // ShadowmeldPower.ModifyBlockMultiplicative: 2^Amount on its owner's block, any block (PlatingPower.BeforeSideTurnEndEarly's 3, unpowered, as
        // your turn ends: 3 x 2^2 = 12, 9 more of the 20 blocked); its AfterSideTurnEnd, after it, takes it off (PowerCmd.Remove when its owner takes part).
        var state = new SimState { Enemies = { Attacker(id: 0, hp: 50, hit: 20) } };
        state.You.HandCount = 0;
        state.You.Powers = state.You.Powers.With(PowerId.Shadowmeld, amount: 2).With(PowerId.Plating, amount: 3);
        var outcome = SimEngine.Run(state);
        Assert.All(outcome.Branches, branch => Assert.False(branch.You.Powers.Has(PowerId.Shadowmeld)));
        var unmultiplied = state.Clone();
        unmultiplied.You.Powers = unmultiplied.You.Powers.Without(PowerId.Shadowmeld);
        Assert.Equal(SimEngine.Run(unmultiplied).TakenMax - 9, outcome.TakenMax);
    }

    [Fact]
    public void InsatiableDominionSetsItsDamageFromTheTurnNumberAsItLands()
    {
        // InsatiableDominionPower.AfterApplied: RefreshDamage, Damage = DisplayAmount = 2 + (Owner.Player?.PlayerCombatState?.TurnNumber).GetValueOrDefault()
        // (on turn 3, 5); AfterSideTurnEndLate deals it to its owner (unpowered, no dealer) as their turn ends.
        var state = new SimState { TurnNumber = 3, Enemies = { Attacker(id: 0, hp: 50, hit: 0) } };
        state.You.HandCount = 0;
        var play = new SimPlay { Name = "Applies", Card = new SimCardPlay(new SimCard("Applies", SimCardType.Skill), Who.You, Who.None, PlayIndex: 0, PlayCount: 1, AutoPlay: false) };
        play.Body.Add(new ApplyPowerAction(PowerId.InsatiableDominion, Amount: 1) { To = ApplyPowerAction.Where.You });
        var outcome = SimEngine.Run(state, play);
        Assert.Equal(5, outcome.TakenMax);
        Assert.Equal(5, Assert.Single(outcome.Branches).You.Fields[PowerId.InsatiableDominion.Name + ".Var.Damage"]);
    }

    [Fact]
    public void ConstrictAndMagicBombGoWithTheirApplier()
    {
        // ConstrictPower.AfterDeath and MagicBombPower.AfterSideTurnEnd: once the enemy that applied them is dead (here Screaming
        // Flagon kills it at BeforeSideTurnEnd), neither hurts you. Data: the applier's id + 100.
        var state = new SimState { Enemies = { Attacker(id: 0, hp: 5), Attacker(id: 1, hp: 50) } };
        state.You.HandCount = 0;
        state.WithRelic(Who.You, RelicId.ScreamingFlagon, "Damage", value: 5);
        state.You.Powers = state.You.Powers.With(PowerId.Constrict, amount: 4, data: 100).With(PowerId.MagicBomb, amount: 6, data: 100);
        var applierDead = SimEngine.Run(state);
        Assert.Equal(0, applierDead.TakenMax);
        Assert.False(applierDead.Worst.You.Powers.Has(PowerId.Constrict)); // its AfterDeath: PowerCmd.Remove(this) as its applier dies
        Assert.False(applierDead.Worst.You.Powers.Has(PowerId.MagicBomb)); // MagicBombPower.AfterDeath too (read from its code, decision #279)

        // Applied by the enemy that lives: 4 + 6.
        state.You.Powers = state.You.Powers.With(PowerId.Constrict, amount: 4, data: 101).With(PowerId.MagicBomb, amount: 6, data: 101);
        var outcome = SimEngine.Run(state);
        Assert.Equal(10, outcome.TakenMax);
        Assert.False(outcome.Worst.You.Powers.Has(PowerId.MagicBomb)); // it goes once it has gone off
        Assert.True(outcome.Worst.You.Powers.Has(PowerId.Constrict));
    }

    [Fact]
    public void ADeathsDrawAtTheTurnsEndLandsBeforeTheHandActs()
    {
        // Screaming Flagon kills E0 at BeforeSideTurnEnd: CreatureCmd.Damage ends in CreatureCmd.Kill, which runs Hook.AfterDeath as it dies, and
        // GremlinHorn.AfterDeath draws there (CardPileCmd.Draw). DoTurnEnd only then lists the hand's cards with an end-of-turn effect
        // (CombatManager.DoTurnEnd: HasTurnEndInHandEffect), so the Burn it draws burns you this turn.
        var state = new SimState { Enemies = { Attacker(id: 0, hp: 5), Attacker(id: 1, hp: 50) } };
        state.You.Hp = 50;
        state.You.MaxHp = 80;
        state.You.HandCount = 0;
        state.WithRelic(Who.You, RelicId.ScreamingFlagon, "Damage", value: 5);
        state.You.Relics = state.You.Relics.With(RelicId.GremlinHorn, amount: 1);
        state.You.Draw = new SimDrawPile { Rest = { new SimDrawGroup(new SimDrawCard("Burn") { TurnEnd = new TurnEndCard("Burn", "Burn", Amount: 2) }, Count: 5) } };
        var outcome = SimEngine.Run(state);
        Assert.True(outcome.DeadInAll(enemyId: 0));
        Assert.All(outcome.Branches, branch => Assert.Equal(1, branch.You.Drawn));
        Assert.All(outcome.Branches, branch => Assert.Equal(48, branch.You.Hp));
    }

    [Fact]
    public void ACardActingInHandIsItsDamagesCard()
    {
        // Every OnTurnEndInHand passes the card itself as its damage's cardSource (Burn: CreatureCmd.Damage(ctx, base.Owner.Creature, Damage, this,
        // null); Regret: CreatureCmd.Damage(ctx, base.Owner.Creature, CardsInHand, props, this, null)), and the HP-loss passes are told it, as Buffer's
        // `cardSource is BrightestFlame` asks of an HP cost. A power stopping damage from a Burn stops the Burn's, not the Regret's.
        var state = new SimState { Enemies = { Attacker(id: 0, hp: 50) } };
        state.You.Hp = 50;
        state.You.MaxHp = 80;
        state.You.HandCount = 2;
        state.You.Powers = state.You.Powers.With(new PowerId(ReadModelsFile.StopsBurns.Name), amount: 1);
        state.You.TurnEndCards.Add(new TurnEndCard(CardId.Burn.Name, "Burn", Amount: 2) { Source = new SimCard(CardId.Burn.Name, SimCardType.Status) });
        state.You.TurnEndCards.Add(new TurnEndCard(CardId.Regret.Name, "Regret", Amount: 0));
        state.You.Cards = state.You.Cards.With(CardId.Regret, amount: 1); // its BeforeSideTurnEnd counts the hand onto each copy (read from its code: decision #503)
        var outcome = SimEngine.Run(state);
        Assert.Equal(2, outcome.TakenMax); // Regret's 2 (two cards in hand), the Burn's stopped
        Assert.All(outcome.Branches, branch => Assert.Equal(48, branch.You.Hp));
        // A turn-end card read without its card (a test's, an older report's) is a card of its class all the same.
        state.You.TurnEndCards[0] = new TurnEndCard(CardId.Burn.Name, "Burn", Amount: 2);
        Assert.Equal(2, SimEngine.Run(state).TakenMax);
    }

    [Fact]
    public void RegretsCountIsEachCopysOwn()
    {
        // Regret (decision #503: read from its code): BeforeSideTurnEnd stores base.Pile.Cards.Count on each copy in its owner's hand (its CardsInHand,
        // TurnEndCard.Fields), and each copy's OnTurnEndInHand deals its own count, then sets it back to 0. Two in a hand of 5: 5 each. A teammate's
        // counts their hand, not yours.
        var regret = Assert.IsType<ReadModel>(SimModels.Get(CardId.Regret.Name));
        Assert.True(regret.ActsInHand);
        var state = new SimState { Enemies = { Attacker(id: 0, hp: 50) } };
        state.You.Hp = 50;
        state.You.MaxHp = 80;
        state.You.HandCount = 5;
        state.You.TurnEndCards.Add(new TurnEndCard(CardId.Regret.Name, "Regret", Amount: 0));
        state.You.TurnEndCards.Add(new TurnEndCard(CardId.Burn.Name, "Burn", Amount: 2));
        state.You.TurnEndCards.Add(new TurnEndCard(CardId.Regret.Name, "Regret", Amount: 0));
        state.You.Cards = state.You.Cards.With(CardId.Regret, amount: 2);
        var mate = new SimPlayer { Hp = 40, MaxHp = 60, HandCount = 3 };
        mate.TurnEndCards.Add(new TurnEndCard(CardId.Regret.Name, "Regret", Amount: 0));
        mate.Cards = mate.Cards.With(CardId.Regret, amount: 1);
        state.Teammates.Add(mate);
        var outcome = SimEngine.Run(state);
        Assert.All(outcome.Branches, branch => Assert.Equal(10, branch.UnblockableTaken));
        Assert.All(outcome.Branches, branch => Assert.Equal(38, branch.You.Hp)); // 5 + 2 (the Burn) + 5
        Assert.All(outcome.Branches, branch => Assert.Equal(37, branch.Teammates[0].Hp));
    }

    [Fact]
    public void BadLuckAndBeckonDealTheirCopysOwnHpLossFromThemselves()
    {
        // Bad Luck and Beckon (decision #505: read from their code): OnTurnEndInHand deals base.DynamicVars.HpLoss.BaseValue to its owner, Unblockable |
        // Unpowered | Move, from itself: each copy's own HpLoss, carried on its TurnEndCard (ReadModel.InHandValue). No hook of theirs: no listener. 13 + 6
        // through 20 block, in hand order with a Burn's 2 between (blocked): 19 unblockable, the Burn's 2 off the block. A teammate's Beckon is theirs.
        var badLuck = Assert.IsType<ReadModel>(SimModels.Get(CardId.BadLuck.Name));
        Assert.True(badLuck.ActsInHand);
        Assert.False(badLuck.ListensAsACard);
        Assert.Equal("HpLoss", badLuck.InHandValue);
        var state = new SimState { Enemies = { new SimEnemy { Id = 0, Name = "E0", Hp = 50 } } };
        state.You.Hp = 50;
        state.You.MaxHp = 80;
        state.You.Block = 20;
        state.You.TurnEndCards.Add(new TurnEndCard(CardId.BadLuck.Name, "Bad Luck", Amount: 13) { Source = new SimCard(CardId.BadLuck.Name, SimCardType.Curse) });
        state.You.TurnEndCards.Add(new TurnEndCard(CardId.Burn.Name, "Burn", Amount: 2));
        state.You.TurnEndCards.Add(new TurnEndCard(CardId.Beckon.Name, "Beckon", Amount: 6) { Source = new SimCard(CardId.Beckon.Name, SimCardType.Status) });
        var mate = new SimPlayer { Hp = 40, MaxHp = 60, HandCount = 3 };
        mate.TurnEndCards.Add(new TurnEndCard(CardId.Beckon.Name, "Beckon", Amount: 6));
        state.Teammates.Add(mate);
        var outcome = SimEngine.Run(state);
        Assert.All(outcome.Branches, branch => Assert.Equal(19, branch.UnblockableTaken));
        Assert.All(outcome.Branches, branch => Assert.Equal(31, branch.You.Hp));
        Assert.All(outcome.Branches, branch => Assert.Equal(34, branch.Teammates[0].Hp));
        // A copy's own value, not its class's: a Bad Luck read at 2 deals 2.
        var other = new SimState { Enemies = { new SimEnemy { Id = 0, Name = "E0", Hp = 50 } } };
        other.You.Hp = 50;
        other.You.MaxHp = 80;
        other.You.TurnEndCards.Add(new TurnEndCard(CardId.BadLuck.Name, "Bad Luck", Amount: 2));
        Assert.All(SimEngine.Run(other).Branches, branch => Assert.Equal(48, branch.You.Hp));
    }

    [Fact]
    public void AWithersDamageIsItsCopysOwn()
    {
        // Burn, Decay, Infection, Toxic and Wither (decision #506: read from their code): OnTurnEndInHand deals base.DynamicVars.Damage (its BaseValue,
        // Unpowered | Move) to its owner from itself, each copy's own Damage carried on its TurnEndCard. A Wither Aeonglass made stronger (FakeUpgrade: 6) and a
        // plain one (3), a Burn (2) and a Toxic (5) through 4 block: 4 blocked, 12 taken. No hook of theirs: no listener. The engine has no rule of its own left.
        foreach (var card in new[] { CardId.Burn, CardId.Decay, CardId.Infection, CardId.Toxic, CardId.Wither })
        {
            var read = Assert.IsType<ReadModel>(SimModels.Get(card.Name));
            Assert.True(read.ActsInHand);
            Assert.False(read.ListensAsACard);
            Assert.Equal("Damage", read.InHandValue);
        }
        var state = new SimState { Enemies = { new SimEnemy { Id = 0, Name = "E0", Hp = 50 } } };
        state.You.Hp = 50;
        state.You.MaxHp = 80;
        state.You.Block = 4;
        state.You.TurnEndCards.Add(new TurnEndCard(CardId.Wither.Name, "Wither+1", Amount: 6) { Source = new SimCard(CardId.Wither.Name, SimCardType.Status) });
        state.You.TurnEndCards.Add(new TurnEndCard(CardId.Burn.Name, "Burn", Amount: 2));
        state.You.TurnEndCards.Add(new TurnEndCard(CardId.Wither.Name, "Wither", Amount: 3));
        state.You.TurnEndCards.Add(new TurnEndCard(CardId.Toxic.Name, "Toxic", Amount: 5));
        var outcome = SimEngine.Run(state);
        Assert.All(outcome.Branches, branch => Assert.Equal(38, branch.You.Hp));
        Assert.All(outcome.Branches, branch => Assert.Equal(0, branch.UnblockableTaken));
    }

    [Fact]
    public void ARegretThatJoinsTheHandAfterTheCountDealsItsOwn()
    {
        // Each copy keeps its own count (TurnEndCard.Fields), not one by its place: a copy joining the hand after the count (one its BeforeSideTurnEnd never
        // ran for) deals its own 0, and the counted copy its count, then each is back at 0.
        var regret = Assert.IsType<ReadModel>(SimModels.Get(CardId.Regret.Name));
        var state = new SimState { Enemies = { Attacker(id: 0, hp: 50) } };
        state.You.Hp = 50;
        state.You.MaxHp = 80;
        state.You.HandCount = 4;
        state.You.TurnEndCards.Add(new TurnEndCard(CardId.Regret.Name, "Regret", Amount: 0));
        state.SideEnding = TurnSide.Players;
        state.EndOfTurnNow = true;
        var counted = Assert.Single(regret.BeforeSideTurnEnd(state, Who.You));
        Assert.Equal(4, counted.You.TurnEndCards[0].Fields?["CardsInHand"]);
        counted.You.TurnEndCards = new List<TurnEndCard>(counted.You.TurnEndCards) { new(CardId.Regret.Name, "Regret", Amount: 0) };
        counted.You.HandCount = 5;
        var late = Assert.Single(regret.RunInHand(counted, Who.You, index: 1));
        Assert.Equal(50, late.You.Hp);
        var first = Assert.Single(regret.RunInHand(late, Who.You, index: 0));
        Assert.Equal(46, first.You.Hp);
        Assert.All(first.You.TurnEndCards, card => Assert.Null(card.Fields));
    }

    [Fact]
    public void DemiseIgnoresYourBlockAndConstrictUsesIt()
    {
        var state = new SimState { Enemies = { Attacker(id: 0, hp: 50) } };
        state.You.Block = 10;
        state.You.Powers = state.You.Powers.With(PowerId.Demise, amount: 3).With(PowerId.Constrict, amount: 4);
        var outcome = SimEngine.Run(state);
        Assert.Equal(3, outcome.TakenMax);
        Assert.Equal(6, outcome.Worst.BlockAtEnemyTurn);
    }

    [Fact]
    public void CardsInHandHitThroughTheDamagePipeline()
    {
        // Burn's 5 under Intangible is 1 (IntangiblePower.ModifyDamageCap), so it takes 1 block, not 5; Regret counts the hand.
        var state = new SimState { Enemies = { Attacker(id: 0, hp: 50) } };
        state.You.Block = 10;
        state.You.HandCount = 3;
        state.You.Powers = state.You.Powers.With(PowerId.Intangible, amount: 1);
        state.You.TurnEndCards.Add(new TurnEndCard("Burn", "Burn+", Amount: 5));
        state.You.TurnEndCards.Add(new TurnEndCard("Regret", "Regret", Amount: 0));
        state.You.Cards = state.You.Cards.With(CardId.Regret, amount: 1); // its BeforeSideTurnEnd counts the hand onto each copy (read from its code: decision #503)
        var outcome = SimEngine.Run(state);
        Assert.Equal(9, outcome.Worst.BlockAtEnemyTurn);
        Assert.Equal(1, outcome.TakenMax); // Regret's 3, capped at 1 HP too

        state.You.Powers = PowerSet.Empty;
        outcome = SimEngine.Run(state);
        Assert.Equal(5, outcome.Worst.BlockAtEnemyTurn);
        Assert.Equal(3, outcome.TakenMax);
    }
}
