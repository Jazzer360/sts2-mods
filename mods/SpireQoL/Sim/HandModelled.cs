namespace SpireQoL.Sim;

/// <summary>
/// A game rule the simulator keeps by hand (decision #209): the simulator's code that follows it, and the game's methods it stands in for
/// (Class.Method, as the decompile names them). A game update that changes one of those methods is a change to review here.
/// </summary>
/// <param name="Rule">What the rule is, in the game's words.</param>
/// <param name="Simulator">The simulator's methods that follow it (Type.Method).</param>
/// <param name="Game">The game's methods it stands in for (Class.Method).</param>
public sealed record HandModelledRule(string Rule, IReadOnlyList<string> Simulator, IReadOnlyList<string> Game);

/// <summary>
/// The method list (decision #195's last step, decision #209): every game method the simulator still follows by hand, so a game update's code
/// diff narrows to what matters. Its engine rules are here, each with the game methods it stands in for; the hand-written models and the
/// adapter's per-class rules are listed from the code by HandModelledTests (catalog), which writes Snapshots/hand-modelled.txt and fails when a
/// SimEngine method is neither a rule's nor plumbing, or when a game method named here is on neither branch.
/// </summary>
public static class HandModelled
{
    /// <summary>The engine's rules, each with the game's methods it stands in for.</summary>
    public static readonly IReadOnlyList<HandModelledRule> Engine = new HandModelledRule[]
    {
        new("A potion's use (decision #313): it leaves its owner's belt, BeforePotionUsed, its body (its OnUse read from its code), the log, AfterPotionUsed while its owner lives; a potion procured into a belt with room, AfterPotionProcured (decision #362)",
            new[] { "SimEngine.RunPotionUse", "SimEngine.RunProcurePotion" },
            new[] { "PotionModel.OnUseWrapper", "PotionModel.RemoveBeforeUse", "Hook.BeforePotionUsed", "Hook.AfterPotionUsed", "PotionCmd.TryToProcure", "Hook.AfterPotionProcured" }),
        new("A card play: its shape (play count, result location), each play's hooks and its body in its program's order",
            new[] { "SimEngine.RunCardPlay", "SimEngine.PlayOnce", "SimEngine.RunEnchantment", "SimEngine.DecideCardPlay", "SimEngine.PlayedOntoDrawPile", "SimEngine.PlayedIntoDiscardPile", "SimEngine.PlayedIntoExhaustPile", "SimEngine.ApplyPlay", "SimEngine.ApplyPlayTo", "SimEngine.RunScript", "SimEngine.RunScriptTo", "SimEngine.Count", "SimEngine.CardResolved", "SimEngine.RunFixedHits" },
            new[] { "CardModel.OnPlayWrapper", "EnchantmentModel.OnPlay", "Hook.ModifyCardPlayCount", "Hook.AfterModifyingCardPlayCount", "Hook.ModifyCardPlayResultLocation", "Hook.BeforeCardPlayed", "Hook.AfterCardPlayed", "CardCmd.AutoPlay" }),
        new("A card changed during its play: an upgrade of the card in play makes its later plays its upgraded copy's (read by the adapter from an upgraded copy), a keyword added stays on it",
            new[] { "SimEngine.UpgradeCardInPlay", "SimEngine.KeywordCardInPlay", "SimEngine.WithKeywords" },
            new[] { "CardCmd.Upgrade", "CardModel.UpgradeInternal", "CardModel.FinalizeUpgradeInternal", "CardCmd.ApplyKeyword", "CardModel.AddKeyword" }),
        new("Cards in a player's piles upgraded (decision #347): no hook runs, so what changes is what a later step reads of them: a hand card acting as the turn ends or auto-played, a card of an upgraded pile drawn or played from it, a card playing itself from the exhaust pile",
            new[] { "SimEngine.UpgradeCards", "SimEngine.UpgradeInHand" },
            new[] { "CardCmd.Upgrade", "CardModel.UpgradeInternal", "CardModel.FinalizeUpgradeInternal" }),
        new("A card in a hand you pick made Ethereal (decision #348): one there not Ethereal on its own, which then exhausts as the turn ends",
            new[] { "SimEngine.EtherealInHand" },
            new[] { "CardCmd.ApplyKeyword", "CardModel.AddKeyword", "CombatManager.DoTurnEnd" }),
        new("A card's keywords (decision #481): its own (KeywordSources.Local), then every listener's keyword pass on it (Hex's Ethereal on its owner's Hexed cards); a hand card Ethereal only through a pass is asked it again as its owner's turn ends, and exhausts only if it's Ethereal then",
            new[] { "SimEngine.KeywordAdded" },
            new[] { "CardModel.GetKeywordsWithSources", "Hook.ModifyKeywordsInCombat", "CombatManager.DoTurnEnd" }),
        new("A card's X (decision #489): an X-cost card's OnPlay resolves it on each play, the energy it captured or the stars it spent through every listener's X pass in turn; a pass that changes it acts on that play (the X itself read live by the adapter)",
            new[] { "SimEngine.XPassesActed" },
            new[] { "CardModel.ResolveEnergyXValue", "CardModel.ResolveStarXValue", "Hook.ModifyXValue" }),
        new("A hand card's live energy cost (decision #334): its cost before global modifiers, then every listener's cost pass, then every Late pass, at least 0; Simpleton's cheapest by it",
            new[] { "SimEngine.HandCost", "SimEngine.LiveCost", "SimEngine.Cheapest" },
            new[] { "CardEnergyCost.GetWithModifiers", "CardEnergyCost.GetResolved", "Hook.ModifyEnergyCostInCombat", "SimpletonPower.AfterAutoPostPlayPhaseEntered" }),
        new("A hand card's live star cost (decision #386): its star cost before the listeners' pass, then every listener's star cost pass",
            new[] { "SimEngine.HandStarCost" },
            new[] { "CardModel.GetStarCostWithModifiers", "CardModel.CurrentStarCost", "Hook.ModifyStarCost" }),
        new("Cards afflicted by a loop over a player's cards (decision #475): one mark per card type a loop gave its cards with none, an affliction a loop took off them all, what a card's affliction reads; an auto-played card a listener's ShouldPlay says no to goes to its result pile unplayed",
            new[] { "SimEngine.AfflictCards", "SimEngine.ClearAfflictions", "SimEngine.AfflictionOf", "SimEngine.ShouldPlay", "SimEngine.RefusesToPlay", "SimEngine.AsksShouldPlay", "SimEngine.InvincibleRefused" },
            new[] { "CardCmd.Afflict", "CardCmd.ClearAffliction", "CardModel.Affliction", "CardCmd.AutoPlay", "Hook.ShouldPlay" }),
        new("A player's whole hand exhausted by a loop over its cards (decision #486: Pael's Eye's): each card an exhaust its listeners hear, its card not known; nothing left in the hand after",
            new[] { "SimEngine.ExhaustWholeHand" },
            new[] { "CardCmd.Exhaust", "CardPile.GetCards" }),
        new("A card in a hand made free this turn: the game's random pick among the cards that cost, what a simulation reads of it (the cheapest card at the turn's end)",
            new[] { "SimEngine.FreeInHand" },
            new[] { "CardModel.SetToFreeThisTurn", "CardModel.CostsEnergyOrStars" }),
        new("A pick of the player's inside a play where what follows reads which card it took (decision #437): a branch per card it could be, the pick recorded; the card picked from the hand the one every change the play makes to its pick lands on, a replay picking again; where the game's log of each choice is given (the play audit's: decision #438), only the options it matches",
            new[] { "SimEngine.Choose", "SimEngine.ChooseAmong", "SimEngine.MadeMatch", "SimEngine.ProfileOptions", "SimEngine.PickInHand" },
            new[] { "CardSelectCmd.FromHand", "CardSelectCmd.FromCombatPile", "CardSelectCmd.LogChoice" }),
        new("A player's hand checked for empty (decision #436): once their card's play or potion's use has resolved, Hook.AfterHandEmptied where the fight goes on, no card or potion of theirs is still being played and their hand holds nothing; the turn's phase as the simulation stands",
            new[] { "SimEngine.HandEmptied", "SimEngine.TurnPhaseOf" },
            new[] { "CombatManager.CheckForEmptyHand", "CombatManager.IsExecutingCardOrPotionEffect", "CardModel.OnPlayWrapper", "PotionModel.OnUseWrapper", "Hook.AfterHandEmptied" }),
        new("Cards' energy cost changed by a play (decision #435): a local modifier after their others, absolute or relative, reduce-only or not, at least 0 once worked out, an X cost or one below 0 before any modifier keeping its own; what a simulation reads of it (the cheapest card at the turn's end, Mummified Hand's pick)",
            new[] { "SimEngine.ChangeCosts", "SimEngine.ChangedCost", "SimEngine.ChangedPick", "SimEngine.ChangeTaken" },
            new[] { "CardEnergyCost.SetThisCombat", "CardEnergyCost.SetThisTurnOrUntilPlayed", "CardEnergyCost.SetThisTurn", "CardEnergyCost.SetUntilPlayed", "CardEnergyCost.AddThisCombat",
                "CardEnergyCost.AddUntilPlayed", "CardEnergyCost.AddThisTurn", "CardEnergyCost.AddThisTurnOrUntilPlayed", "CardEnergyCost.GetWithModifiers", "LocalCostModifier.Modify",
                "CardModel.SetToFreeThisTurn", "CardModel.SetToFreeThisCombat", "PlayerCombatState.EndOfTurnCleanup" }),
        new("Damage to a creature: the damage math, its results worked out then applied (beta; main tells Before Damage Received first: BranchRules.DamageWorkedOutFirst), block, the HP-loss pipeline, a death held back, the hit's reactions, a player's max HP lost (HP above it lost first as a damage); on a player the same landing for every damage (an enemy's attack, a card's HP cost, a hook's): the creature the redirect hooks name before block and past it (Wuppy's Loyalty, Die For You: read from their code), and its own result told",
            new[] { "SimEngine.Damage", "SimEngine.ModifiedDamage", "SimEngine.CalcDamage", "SimEngine.PlainDamage", "SimEngine.AnyListensToDamage", "SimEngine.HpLossPipeline", "SimEngine.HpLossAmount", "SimEngine.HpLossPhase", "SimEngine.HpLossFor", "SimEngine.TellHpLoss", "SimEngine.ReceivedFirst", "SimEngine.TellReceived", "SimEngine.HpLossOnPlayer",
                "SimEngine.PlayerDamaged", "SimEngine.Lands", "SimEngine.LandBlockable", "SimEngine.LoseHp", "SimEngine.Lose", "SimEngine.AtZero", "SimEngine.PlayHp", "SimEngine.BiggestHit",
                "SimEngine.HitOnce", "SimEngine.HitDamage", "SimEngine.AfterTheHit", "SimEngine.TellDeferred", "SimEngine.HitAll", "SimEngine.HitRandom", "SimEngine.RandomTarget", "SimEngine.LeastHp", "SimEngine.ProcHitOn", "SimEngine.ProcDamageAll", "SimEngine.ProcDamageRandom",
                "SimEngine.ProcDamageOn", "SimEngine.ProcDamagePlayer", "SimEngine.LoseMaxHp", "SimEngine.ProcDamageOsty", "SimEngine.DamagePlayer", "SimEngine.RunDamage", "SimEngine.IntentDamage", "SimEngine.WithoutEnchantment", "SimEngine.DamageAllEnemies",
                "SimEngine.RedirectTarget", "SimEngine.PetDamaged", "SimEngine.PetHp" },
            new[] { "CreatureCmd.Damage", "CreatureCmd.LoseMaxHp", "CreatureCmd.SetMaxHp", "Hook.ModifyDamage", "Hook.AfterModifyingDamageAmount", "Hook.BeforeDamageReceived", "Hook.ModifyHpLost", "Hook.AfterModifyingHpLostBeforeOsty",
                "Hook.AfterModifyingHpLostAfterOsty", "Hook.ModifyPreBlockDamageTarget", "Hook.ModifyUnblockedDamageTarget", "Hook.AfterBlockBroken", "Hook.AfterDamageGiven",
                "Hook.AfterDamageReceived", "Hook.ShouldDie", "Hook.AfterPreventingDeath", "Creature.DamageBlockInternal", "Creature.LoseHpInternal", "CreatureCmd.GetDamageResults", "CreatureCmd.ApplyDamageResults" }),
        new("An attack: its hits, their targets (a random one a branch each), the attack's hooks",
            new[] { "SimEngine.RunAttack", "SimEngine.HitCount", "SimEngine.EnemyAttackHook" },
            new[] { "AttackCommand.Execute", "DamageCmd.Attack", "Hook.BeforeAttack", "Hook.AfterAttack", "Hook.ModifyAttackHitCount" }),
        new("Block: the block math, its hooks, a power's or relic's block, block lost",
            new[] { "SimEngine.BlockOnce", "SimEngine.BlockBaseNow", "SimEngine.CalcBlock", "SimEngine.GainBlock", "SimEngine.ShareBlock", "SimEngine.ProcBlock", "SimEngine.ProcBlockFor", "SimEngine.EnemyBlock", "SimEngine.RunBlock", "SimEngine.StripBlock", "SimEngine.LoseBlock" },
            new[] { "CreatureCmd.GainBlock", "Hook.ModifyBlock", "Hook.AfterModifyingBlockAmount", "Hook.BeforeBlockGained", "Hook.AfterBlockGained", "CreatureCmd.LoseBlock", "Creature.GainBlockInternal" }),
        new("A power lands: the amount given, the amount received (each listener's Try in turn, Artifact's among them: decision #331), the players' scaling of a new one on an enemy (its class's own scaling read from its code: decision #234), its instances and copies, the listeners told; a power changed, decremented or removed, gone at the amount its class's AllowNegative says, its AfterRemoved told as it goes; a duration tick skipped once for a debuff new on the players' side (SkipNextDurationTick)",
            new[] { "SimEngine.ApplyPower", "SimEngine.CardSourceOf", "SimEngine.AmountGiven", "SimEngine.AmountReceived", "SimEngine.ApplyAndTell", "SimEngine.ApplyInHit", "SimEngine.Tell", "SimEngine.RunApplyPower", "SimEngine.LandsAsDebuff", "SimEngine.ApplyPowerOf", "SimEngine.AmountOf", "SimEngine.MovePowers", "SimEngine.DecrementPower", "SimEngine.RemovePower", "SimEngine.RemoveEveryPowerBut", "SimEngine.TellRemoved", "SimEngine.CanReceivePowers", "SimEngine.NewInstanceTickSkip", "SimEngine.SpendsTickSkip" },
            new[] { "PowerCmd.Apply", "PowerCmd.ModifyAmount", "PowerModel.GetTypeForAmount", "PowerModel.ShouldRemoveDueToAmount", "PowerModel.ApplyInternal", "PowerCmd.FindExistingInstanceForStacking", "PowerCmd.Decrement", "PowerCmd.Remove", "PowerModel.AfterRemoved", "PowerCmd.TickDownDuration", "Hook.ModifyPowerAmountGiven", "Hook.ModifyPowerAmountReceived", "Hook.AfterModifyingPowerAmountReceived",
                "Hook.AfterModifyingPowerAmountGiven", "Hook.BeforePowerAmountChanged", "Hook.AfterPowerAmountChanged", "Creature.ApplyPowerInternal", "Creature.CanReceivePowers", "Hook.ShouldAllowHitting" }),
        new("A temporary Strength or Dexterity power lands as the stat its BeforeApplied gives (more of it, the more: its AfterPowerAmountChanged), the power itself kept by the stat that landed, its own turn's end read from its code (decision #496); a card's, a hook's or an enemy move's (decision #499)",
            new[] { "SimEngine.KeepTemporary" },
            new[] { "TemporaryStrengthPower.BeforeApplied", "TemporaryStrengthPower.AfterPowerAmountChanged", "TemporaryDexterityPower.BeforeApplied", "TemporaryDexterityPower.AfterPowerAmountChanged" }),
        new("A power's copies aimed at players (decision #321): one instance per player it's aimed at (its Target, or the Player its class keeps), each with its own amount; one copy changed (PowerCmd.ModifyAmount of that instance: Hook.BeforePowerAmountChanged with its card, the amount given, the listeners told: decision #497), gone at 0 with its own AfterRemoved; a play's test of the copy on a holder aimed at a player, its change, and a new copy aimed as it lands (decision #322)",
            new[] { "SimEngine.AimedAmount", "SimEngine.AimedAt", "SimEngine.AimNewCopy", "SimEngine.ModifyAimedCopy", "SimEngine.RemoveAimedCopy", "SimEngine.AimHolderOf", "SimEngine.AimedPlayerOf", "SimEngine.RunModifyAimed" },
            new[] { "PowerModel.Target", "PowerCmd.ModifyAmount", "Hook.BeforePowerAmountChanged", "PowerCmd.Remove", "PowerModel.ShouldRemoveDueToAmount" }),
        new("A play's spread of its target's debuffs onto the other enemies (its loops read from the card's code, decision #293): each power whose amount is a debuff (its class's Type, StackType and AllowNegative read from its code), taken where the code takes them, onto every other hittable enemy as PowerCmd applies it",
            new[] { "SimEngine.KeepTargetDebuffs", "SimEngine.SpreadKeptDebuffs" },
            new[] { "PowerModel.GetTypeForAmount" }),
        new("Draws: a full hand, No Draw, the discard pile shuffled in (a card its enchantment puts on top, read from its code), the drawn card's reactions",
            new[] { "SimEngine.DrawCards", "SimEngine.DrawOne", "SimEngine.DrawsStopped", "SimEngine.DrawPrevented", "SimEngine.Drawn", "SimEngine.DrawReactions", "SimEngine.DrawsFromPile", "SimEngine.RoomIn", "SimEngine.RoomFor", "SimEngine.MaybeSkippedIn", "SimEngine.ReadsHandSize", "SimEngine.JoinHand", "SimEngine.RunDrawnCard", "SimDrawPile.Shuffled", "SimDrawPile.ShuffledWithDiscard" },
            new[] { "CardPileCmd.Draw", "CardPileCmd.DrawInternal", "CardPileCmd.Shuffle", "CardPileCmd.ShuffleIfNecessary", "Hook.ShouldDraw", "Hook.AfterPreventingDraw", "Hook.AfterCardDrawn", "Hook.ModifyShuffleOrder", "Hook.AfterShuffle" }),
        new("Cards leaving and joining piles mid-play: taken, discarded, exhausted, made; the card events and their listeners",
            new[] { "SimEngine.RunTakeFromHand", "SimEngine.TakeFromHand", "SimEngine.ChosenCount", "SimEngine.TakeReadsHandSize", "SimEngine.MadeYouMaySkip", "SimEngine.TakenEvents", "SimEngine.TakenKey", "SimEngine.ZeroedMatching", "SimEngine.JoinsTakes", "SimEngine.RunLeaveHand",
                "SimEngine.RunExhaustFromHand", "SimEngine.ExhaustChosenFromDrawPile", "SimEngine.PickDiscardOntoDrawTop", "SimEngine.PickedProfile", "SimEngine.PutOntoDrawTop", "SimEngine.OntoTopOptions", "SimEngine.PickOntoTop", "SimEngine.LessOne", "SimEngine.WithChanges", "SimEngine.PutBack", "SimEngine.WaysOfPicking", "SimEngine.PickFromHand", "SimEngine.FilteredHand", "SimEngine.EachFilteredGoes", "SimEngine.PickedGo", "SimEngine.PickedCardsGo", "SimEngine.PickedCard", "SimEngine.IntoDiscardPile", "SimEngine.WholeHandTaken", "SimEngine.HandHeld", "SimEngine.RollFromHand", "SimEngine.SlyPlays", "SimEngine.KeepsHandChanges", "SimEngine.FollowsPickedCards", "SimEngine.HasTake", "SimEngine.LeaveHandAs", "SimEngine.RunTakeToHand", "SimEngine.PickFromDrawToHand", "SimEngine.TakeToHand", "SimEngine.TakeOne", "SimEngine.Less", "SimEngine.InPile",
                "SimEngine.ProfileIn", "SimEngine.TakenId", "SimEngine.Discarded", "SimEngine.OnTop", "SimEngine.IntoDrawPile", "SimEngine.MadeIntoDrawPile", "SimEngine.AddToHand", "SimEngine.CardEvents", "SimEngine.CardEventsOf", "SimEngine.OneCardEvent", "SimEngine.RunCardEvent",
                "SimEngine.FireCardEvent", "SimEngine.CountEvent", "SimEngine.ProcCardEvent", "SimEngine.Raise", "SimEngine.DrainPending" },
            new[] { "CardCmd.Discard", "CardCmd.DiscardAndDraw", "CardCmd.Exhaust", "CardPileCmd.Add", "CardPileCmd.AddGeneratedCardToCombat", "Hook.AfterCardDiscarded", "Hook.AfterCardExhausted", "Hook.AfterCardChangedPiles",
                "Hook.AfterCardGeneratedForCombat", "PlayerCmd.GainEnergy", "Hook.AfterEnergySpent", "PlayerCmd.GainStars", "Hook.AfterStarsGained", "Hook.AfterStarsSpent" }),
        new("Auto-plays: from the top of the draw pile, from the hand at the turn's end, the cards that play themselves, a card's auto-play of cards in your piles (decision #360)",
            new[] { "SimEngine.AutoPlayFromDraw", "SimEngine.AutoPlayTop", "SimEngine.PlayFromPile", "SimEngine.HellraiserPlays", "SimEngine.InvincibleFromPile", "SimEngine.AutoPlayFromHand", "SimEngine.AutoPostPlay", "SimEngine.AutoPostPlayOf",
                "SimEngine.RunAutoPlayCards", "SimEngine.AutoPlayRandom", "SimEngine.AutoPlayListed", "SimEngine.ListCards", "SimEngine.PlayFromHand", "SimEngine.PlayFromExhaust" },
            new[] { "CardPileCmd.AutoPlayFromDrawPile", "CardCmd.AutoPlay", "Hook.BeforeCardAutoPlayed", "Hook.AfterAutoPostPlayPhaseEntered", "HellraiserPower.AfterCardDrawnEarly", "IAmInvincible.AfterAutoPostPlayPhaseEntered" }),
        new("Orbs: the slots, a channel into them (the front one evoked when they're full), an evoke out of them, the passives' order at the turn's end, " +
            "TriggerPassive's count and its loop, a random orb, and the orb hooks' pipelines; an orb's damage and block as its code's commands run them " +
            "(each orb's own Passive, Evoke and values are read from its code, and Focus, Infused Core, Thunder and Gold-Plated Cables from theirs: decision #214)",
            new[] { "SimEngine.FreshOrb", "SimEngine.ChannelOrb", "SimEngine.ChannelKind", "SimEngine.RunOrb", "SimEngine.Evoke", "SimEngine.EvokeLast", "SimEngine.OrbPassives", "SimEngine.RunOrbPassive", "SimEngine.ChangeFocus",
                "SimEngine.OrbValue", "SimEngine.OrbValuesAgain", "SimEngine.OrbDamage", "SimEngine.OrbHits", "SimEngine.OrbDamageAt", "SimEngine.DeathsOfTheHit", "SimEngine.DeathWaits", "SimEngine.OrbBlock" },
            new[] { "OrbCmd.Channel", "OrbCmd.Evoke", "OrbCmd.EvokeLast", "OrbCmd.EvokeNext", "OrbCmd.Passive", "OrbCmd.AddSlots", "OrbCmd.RemoveSlots", "OrbQueue.BeforeTurnEnd", "OrbModel.GetRandomOrb",
                "OrbModel.TriggerPassive", "OrbModel.ModifyOrbValue", "Hook.ModifyOrbValue", "Hook.AfterOrbChanneled", "Hook.AfterOrbEvoked", "Hook.ModifyOrbPassiveTriggerCount",
                "Hook.AfterModifyingOrbPassiveTriggerCount" }),
        new("Arrows: shot, impaled into the shooter's copy of Impaled (read from its code: decision #477), knocked loose back to their owner (a shot at a dead target keeps its arrow: ArrowCmd.ShootArrowAtTarget retrieves it)",
            new[] { "SimEngine.IsImpaled", "SimEngine.IsImpaledBy", "SimEngine.ImpaledRead", "SimEngine.RunShoot", "SimEngine.RunImpale", "SimEngine.RunDislodgeAll", "SimEngine.DislodgeArrow", "SimEngine.PlaysStartingImpaled" },
            new[] { "ArrowCmd.ShootArrowAtTarget", "ArrowCmd.ImpaleTarget", "ArrowCmd.DislodgeArrow", "ArrowCmd.RetrieveArrow", "ArrowCmd.CreatureIsImpaledByArrow", "ArrowCmd.CreatureIsImpaledByPlayersArrow",
                "ImpaledPower.AddArrow", "ImpaledPower.RemoveFirstArrow", "ImpaledPower.RemoveIfNoArrows", "Hook.AfterArrowShot", "Hook.AfterArrowImpaled", "Hook.AfterArrowDislodged" }),
        new("Osty: the HP he loses for his player, his result in the fight's log and told to the damage hooks (after his player's on beta, before it on main); a summon (his max HP raised and a heal, a revive, a first summon adding him with Die For You, its hooks), a heal of him or a player, and a player's max HP raised and a heal (CreatureCmd.GainMaxHp: decision #335)",
            new[] { "SimEngine.OstyLoses", "SimEngine.OstyDrops", "SimEngine.OstyId", "SimEngine.TellOstyHit", "SimEngine.RecordOstyHit", "SimEngine.OstyDeath", "SimEngine.PetDied", "SimEngine.Summon", "SimEngine.RunSummon", "SimEngine.HealOsty", "SimEngine.RunHeal",
                "SimEngine.GainMaxHp", "SimEngine.RunGainMaxHp" },
            new[] { "Hook.AfterCurrentHpChanged", "Hook.ModifyUnblockedDamageTarget", "Hook.ShouldCreatureBeRemovedFromCombatAfterDeath", "Creature.RemoveAllPowersAfterDeath", "OstyCmd.Summon", "Hook.ModifySummonAmount", "Hook.AfterSummon", "Hook.AfterOstyRevived",
                "CreatureCmd.GainMaxHp", "CreatureCmd.SetMaxHp", "PlayerCmd.AddPet", "CombatHistory.Summoned" }),
        new("Doom's kill (decision #310): each creature of the list the code worked out killed in turn (its deaths' hooks as the engine follows every death), then the listeners told that list; whom it takes is DoomPower's own code, read (KillEachStep, KillEachAction)",
            new[] { "SimEngine.KillEach", "SimEngine.RunKillEach", "SimEngine.TellDiedToDoom" },
            new[] { "DoomPower.DoomKill", "Hook.AfterDiedToDoom" }),
        new("A play's store on other cards' replay counts and on the power it applied (decision #434): the replays a later play in the turn meets (an auto-play from your hand), unknown where which card isn't known; the applied copy's value",
            new[] { "SimEngine.AddReplays", "SimEngine.PlayedLater", "SimEngine.SetAppliedPowerVar" },
            new[] { "CardModel.BaseReplayCount", "CardModel.GetEnchantedReplayCount", "DynamicVar.BaseValue" }),
        new("Poison: Outbreak's trigger of every enemy's poison, and the game's preview of the next tick (the tick itself is PoisonPower's code: decision #201)",
            new[] { "SimEngine.RunModelCommand", "SimEngine.PoisonTick" },
            new[] { "PoisonPower.Trigger", "PoisonPower.CalculateTotalDamageNextTurn" }),
        new("Deaths: the hooks told as each happens (an end-of-turn step's, and what they raise, before the next), a dead enemy's powers gone, the creatures a death adds (each made as the game makes it: its HP none an earlier one of the same death joined with) and those an enemy's move adds (joining after the turn's list of who acts; a random one a branch per pick before the turn), the listeners told it joined (Hook.AfterCreatureAddedToCombat), a dead enemy its death's code brings back, a kill, a stun, a move set; the fight ending with no primary enemy alive unless a listener holds it back; a player's death told to every listener once the damage that killed them is over (decision #454), a death held back told as prevented, then the dead player out of the fight while another lives: their powers off and each one's AfterRemoved, their Osty killed, their hooks off; on beta, one killed during their own attack put out once it's over, the attack hitting no more (decision #456); a dead player hit no more while another lives, your Incoming Damage counting on (decision #459); a death held back healed after its AfterDeath, as its damage ends (decision #460); the deaths a damage brings taken as it ends, after those of a damage it set off, what a death in the enemies' turn sets off run before the next enemy moves, and a dead you out of what your side does while a teammate lives (decision #462)",
            new[] { "SimEngine.AllyDeaths", "SimEngine.PlayerDeaths", "SimEngine.PlayerDeath", "SimEngine.DamageOnEveryPlayerStarts", "SimEngine.DamageOnEveryPlayerEnds", "SimEngine.AnyPlayerDeathToTell", "SimEngine.TellPlayerDeath", "SimEngine.HeldBackDeaths", "SimEngine.StillListening", "SimEngine.AnyPlayerAlive", "SimEngine.CountedOnTheDead", "SimEngine.PutOut", "SimEngine.AttackOver", "SimEngine.RemovePowersAtDeath","SimEngine.DeathCheck", "SimEngine.Spawn", "SimEngine.MoveSpawn", "SimEngine.JoinsSlot", "SimEngine.PickSpawns", "SimEngine.HasPick", "SimEngine.PickTheirSpawns", "SimEngine.SpawnPowers", "SimEngine.AddedToCombat", "SimEngine.Stun", "SimEngine.SetMove", "SimEngine.Revive", "SimEngine.FightEnding", "SimEngine.KillNotYetRun", "SimEngine.DeadHoldsTheFightOpen", "SimEngine.RunExecute", "SimEngine.KillPlayer", "SimEngine.MoveSetHp", "SimEngine.Escape" },
            new[] { "CreatureCmd.Kill", "CreatureCmd.KillWithoutCheckingWinCondition", "Hook.AfterDeath", "Creature.RemoveAllPowersAfterDeath", "Hook.ShouldPowerBeRemovedOnDeath", "Player.DeactivateHooks", "CombatState.IterateHookListeners", "CombatManager.HandlePlayerDeath", "AttackCommand.Execute", "AttackCommand.ExecuteInternal", "CreatureCmd.Add", "Hook.AfterCreatureAddedToCombat", "CreatureCmd.Stun",
                "CombatState.CreateCreature", "Creature.SetUniqueMonsterHpValue", "CreatureCmd.SetMaxAndCurrentHp", "CreatureCmd.SetCurrentHp", "CreatureCmd.SetMaxHp", "CreatureCmd.Escape", "MonsterModel.SetMoveImmediate", "CombatManager.IsCombatEnding", "Hook.ShouldStopCombatFromEnding" }),
        new("The fight's end inside a turn (decisions #301, #469): once no primary enemy is alive and nothing holds it back, a branch's later commands that return at their start then, its combat hooks, a card's later plays and the turn's end don't run; a command with no guard of its own goes on as it does there, a card made then logged and nothing else (decision #473)",
            new[] { "SimEngine.FightOver", "SimEngine.AnyEnding", "SimEngine.Fighting", "SimEngine.WhileFighting", "SimEngine.RunWhileFighting", "SimEngine.RunsAsTheFightEnds", "SimEngine.MadeAsTheFightEnds", "SimEngine.MakesUnloggedAsTheFightEnds", "SimEngine.UnloggedAsTheFightEnds" },
            new[] { "Hook.IterateCombatHookListeners", "CardModel.OnPlayWrapper", "CreatureCmd.Damage", "CreatureCmd.Heal", "CreatureCmd.GainMaxHp", "CreatureCmd.LoseMaxHp", "OstyCmd.Summon", "CardPileCmd.AddGeneratedCardsToCombat" }),
        new("The players' turn's end: its hooks in their places, Ethereal cards, the cards that act in hand (an Ethereal one exhausting once it has acted: decision #508), the hand flushed; none comes where the fight is over, nor to a player out of it, kept for the payouts of the turn's end (decision #487), nor to a hook of it once an earlier part of it won the fight (decision #490)",
            new[] { "SimEngine.EndOfTurn", "SimEngine.EndOfTurnSteps", "SimEngine.Exhausting", "SimEngine.EtherealExhausts", "SimEngine.CardsActInHand", "SimEngine.EtherealAsItActs", "SimEngine.ActsInHandAtTurnEnd", "SimEngine.NoTurnEnds", "SimEngine.NotReachedOnceWon" },
            new[] { "CombatManager.EndPlayerTurnPhaseOneInternal", "CombatManager.EndPlayerTurnPhaseTwoInternal", "CombatManager.DoTurnEnd", "CombatManager.ResolveTurnEndCardEffects", "CombatManager.FlushPlayerHand", "CombatManager.CheckWinCondition", "Hook.BeforeSideTurnEnd",
                "Hook.AfterSideTurnEnd", "Hook.ShouldEtherealTrigger", "Hook.ShouldFlush", "Hook.BeforeFlush" }),
        new("Who takes an extra turn as the players' turn is over (decision #319): each player asked of every listener, Early first; the first that says yes is the source",
            new[] { "SimEngine.ExtraTurns", "SimEngine.ExtraTurnSource" },
            new[] { "CombatManager.SwitchFromPlayerToEnemySide", "Hook.ShouldTakeExtraTurn" }),
        new("The bonuses the players' next turn's start pays, judged on the turn's outcome (decision #483): each listener's for its owner asked as the players' turn is over, its condition as it stands then (the next turn's start's stores before it put in place), or the extra turn the ask just gave it",
            new[] { "SimEngine.NextTurnPayouts" },
            new[] { "CombatManager.StartTurn", "CombatManager.SetupPlayerTurn", "Hook.ModifyHandDraw" }),
        new("The enemies' turn: its start's hooks, block cleared, each move in turn order, its end's hooks, the intents read after a play",
            new[] { "SimEngine.EnemyTurnStart", "SimEngine.StartTheEnemiesTurn", "SimEngine.EnemyTurn", "SimEngine.TheirTurnOpens", "SimEngine.EnemiesMove", "SimEngine.MoveStarts", "SimEngine.RunMove", "SimEngine.EnemyTurnEnd", "SimEngine.EnemyTurnEndSteps", "SimEngine.EnemiesSideStep", "SimEngine.TheirTurnEndUnknownApart", "SimEngine.TheirTurnEndGaps", "SimEngine.TurnEndBlockBack", "SimEngine.ClearsBlock", "SimEngine.IntentsAfter" },
            new[] { "CombatManager.StartTurn", "CombatManager.ExecuteEnemyTurn", "MonsterModel.PerformMove", "Hook.BeforeSideTurnStart", "Hook.AfterSideTurnStart", "Hook.ShouldClearBlock", "Creature.ClearBlock", "CombatManager.EndEnemyTurn", "CombatManager.EndEnemyTurnInternal" }),
        new("The Intent Forecast's later turns (decisions #304, #308): your next turn's start (block cleared, your hand left out) and end with no plays, the enemies' turn start, each enemy's forecast move (a branch per move of a random pick; rolled from its rules on the projected state, decision #309), their turn's end; only what the forecast shows followed (no HP or death), each phase ending on what every outcome shares; each move's hits on you as they land and as its intent reads when your turn starts",
            new[] { "SimEngine.Project", "SimEngine.TheirTurn", "SimEngine.TheirTurnIsOver", "SimEngine.YourNextTurnStarts", "SimEngine.Certainly", "SimEngine.Certain", "SimEngine.CertainSet", "SimEngine.RollChangesItsHits", "SimEngine.HitsOnYou", "SimEngine.HitOnYou", "SimEngine.GiveMoves", "SimEngine.Give", "SimEngine.HitsOf", "SimEngine.LandsOnYou", "SimEngine.Landed", "SimEngine.Rolled", "SimEngine.RolledIn", "SimEngine.AgreedRoll", "SimEngine.WithOutcomes", "SimEngine.NextMoveIs", "SimEngine.JoinedRolls", "SimEngine.StunsSpent" },
            new[] { "CombatManager.StartTurn", "MonsterModel.PerformMove", "AttackIntent.GetSingleDamage", "Creature.PrepareForNextTurn", "MonsterMoveStateMachine.RollMove", "Creature.StunInternal" }),
        new("A move's store to the property of its own monster an attack intent's damage is (decision #337: About to Blow's SteamEruptionDamage, Pressure Gun's CurrentPressureGunDamage), followed in a projection; a later hit's base read from it",
            new[] { "SimEngine.MoveStore", "SimEngine.MoveCounterOfEach", "SimEngine.BaseOf" },
            new[] { "MonsterModel.PerformMove", "AttackIntent.GetSingleDamage" }),
        new("Your next turn's start in a projection (decision #306): its listeners' own code in the game's order (Hook.BeforeSideTurnStart, the block cleared, each player's SetupPlayerTurn hooks, Hook.AfterSideTurnStart, the orbs' turn-start passives), its participants the players and their pets; your hand and draws left out; a listener it doesn't follow there unknown",
            new[] { "SimEngine.YourTurnStart", "SimEngine.ClearPlayersBlock", "SimEngine.YourTurnStartGaps" },
            new[] { "CombatManager.StartTurn", "CombatManager.SetupPlayerTurn", "Creature.AfterTurnStart", "Hook.BeforeSideTurnStart", "Hook.AfterEnergyReset", "Hook.BeforeHandDraw", "Hook.AfterPlayerTurnStart", "Hook.AfterSideTurnStart", "OrbQueue.AfterTurnStart" }),
        new("An enemy's next move, rolled as your next turn starts, from its move rules on a simulated state (decision #307): after a stun, the move it named; else what follows the move on screen",
            new[] { "SimEngine.NextMoveAttacks" },
            new[] { "Creature.PrepareForNextTurn", "MonsterModel.RollMove", "MonsterMoveStateMachine.RollMove", "Creature.StunInternal", "MonsterModel.IntendsToAttack" }),
        new("An attack's results (decision #421): each damage result of its hits, kept while a listener asks them, for its AfterAttack listeners",
            new[] { "SimEngine.RecordAttackResult" },
            new[] { "AttackCommand.Results", "AttackCommand.Execute" }),
        new("A heal: up to max HP",
            new[] { "SimEngine.Heal" },
            new[] { "CreatureCmd.Heal", "Creature.HealInternal" }),
        new("An HP change told to its listeners (decision #424): a damage result's HP lost, a kill's, a heal's amount asked, an HP set, each where the game tells it",
            new[] { "SimEngine.TellHpChanged" },
            new[] { "Hook.AfterCurrentHpChanged", "CreatureCmd.Damage", "CreatureCmd.KillWithoutCheckingWinCondition", "CreatureCmd.Heal", "CreatureCmd.SetCurrentHp" }),
        new("The fight's log: what each event adds, the counts the questions to it read",
            new[] { "SimEngine.Record", "SimEngine.HistoryCount", "SimEngine.RecordCardEvent", "SimEngine.RecordPlay", "SimEngine.DrawnType", "SimEngine.RecordDamageReceived", "SimEngine.TurnCountsStartOver" },
            new[] { "CombatHistory.Add" }),
        new("The listeners: who hears a hook, in the game's order, a dead enemy's powers left out",
            new[] { "SimEngine.Listeners", "SimEngine.ListenersWith", "SimEngine.BuildListeners", "SimEngine.ListenerOrder", "SimEngine.DeadMask", "SimEngine.Listening", "SimEngine.CurrentSets", "SimEngine.SameSets", "SimEngine.AnyModelled", "SimEngine.Hook", "SimEngine.HookStep", "SimEngine.HookOnEach", "SimEngine.Listens" },
            new[] { "CombatState.IterateHookListeners" }),
    };

    /// <summary>
    /// The adapter's rules for one class by its name, of the kinds no read model covers yet (enchantments, afflictions, potions, orbs: decision
    /// #208's measurement, Snapshots/model-kinds.txt), each with the game methods it stands in for.
    /// </summary>
    public static readonly IReadOnlyList<HandModelledRule> Adapter = new HandModelledRule[]
    {
        new("Enchantments' damage and block math on a replay (the game's own math, called live, for the first play): Momentum, Goopy, Vigorous",
            new[] { "PlayGrowth.Of" },
            new[] { "Momentum.OnPlay", "Goopy.AfterCardPlayed", "Vigorous.AfterCardPlayed", "EnchantmentModel.EnchantDamageAdditive", "EnchantmentModel.EnchantBlockAdditive" }),
        new("Fairy in a Bottle and Lizard Tail: a death held back, healed from 0",
            new[] { "SimEngine.Lose", "SimEngine.AtZero" },
            new[] { "FairyInABottle.ShouldDie", "FairyInABottle.AfterPreventingDeath", "LizardTail.ShouldDieLate", "LizardTail.AfterPreventingDeath" }),
    };

    /// <summary>
    /// The engine's methods that follow no game rule of their own: the search (branches, merging, the work caps), the state's bookkeeping, the
    /// program's conditions asked of the state, and the outcome's reading.
    /// </summary>
    public static readonly IReadOnlyList<string> Plumbing = new[]
    {
        "SimEngine.Run", "SimEngine.RunAction", "SimEngine.RunWithout", "SimEngine.Owner", "SimEngine.Lists", "SimEngine.ReadFor", "SimEngine.Candidates", "SimEngine.Listed", "SimEngine.AnyMayActOnTheEnemiesSide", "SimEngine.Then", "SimEngine.AnyListens", "SimEngine.OrbLabel", "SimEngine.Merge", "SimEngine.MergeAll", "SimEngine.MergeLater", "SimEngine.MergeEqualPicks", "SimEngine.LeaveOutEqualWay", "SimEngine.WholeWays", "SimEngine.ShareOfItsWay", "SimEngine.SameEnds", "SimEngine.Parted", "SimEngine.AllGoOn", "SimEngine.HasPrefix", "SimEngine.LeaveOut", "SimEngine.Detached", "SimEngine.Scratch", "SimEngine.Capped", "SimEngine.MarkUnread", "SimEngine.PlayResults", "SimEngine.PlayEndsOf", "SimEngine.PowersChanged", "SimEngine.PowersChangedOn", "SimEngine.FieldsPower", "SimEngine.Breakdown",
        "SimEngine.Title", "SimEngine.Var", "SimEngine.VarValue", "SimEngine.VarTotal", "SimEngine.PowersOf", "SimEngine.SetPowers", "SimEngine.RelicsOf", "SimEngine.SetRelics", "SimEngine.PowerOn",
        "SimEngine.HasPower", "SimEngine.FieldsOf", "SimEngine.SetField", "SimEngine.SetFields", "SimEngine.TurnOf", "SimEngine.TallyFor", "SimEngine.CountOf", "SimEngine.MostOf", "SimEngine.RunWhen",
        "SimEngine.RunAsk", "SimEngine.Prepend", "SimEngine.Holds", "SimEngine.HoldsNow", "SimEngine.Compares", "SimEngine.IsConditionFilter", "SimEngine.HandFilters", "SimEngine.Flattened", "SimEngine.ConditionParts",
    };
}
