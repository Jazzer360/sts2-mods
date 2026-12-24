# Changelog

All notable changes to the mods in this repo. Format: [Keep a Changelog](https://keepachangelog.com/en/1.1.0/). Versions follow [SemVer](https://semver.org/). Each mod is versioned separately; entries are grouped under the mod they affect.

Every pull request or commit that changes behavior adds a line under **Unreleased**. When a mod is released, its Unreleased entries move under a version heading with the date and the game version it was tested on.

## [Unreleased]

### Spire QoL 2.2.3
In multiplayer, a teammate's Stampede or Simpleton no longer turns your predictions into a `?`: every card their hand could hold is followed.

#### Fixed
- Multiplayer: in an extra turn only some players take (The Hanged Man, Ambergris, Pael's Eye), Incoming Damage, Teammate Incoming Damage and the Death Skull run its end for those players alone, as the game does. In a teammate's extra turn your Plating, orbs, cards in hand and end-of-turn relics counted a second time, and in yours theirs did; your hand also kept its tabs and lethal tags in a turn you can't play a card in.
- Multiplayer: a teammate's relic that counts turns (Stone Calendar) goes by their own turn number, which isn't yours once one of you has had an extra turn.
- A card's prediction no longer fails now and then with an error (its tabs and Play Preview missing until the next change on the board): the searches of a card's targets run at the same time from one board, and one could read what another was just writing down on it.
- The creatures an enemy's death brings in are predicted in the slot the game puts them in (the Phrog Parasite's Wrigglers, the next Axebot, Surprise's gremlins), where the prediction didn't know it; the forecast check no longer reports a mismatch when an enemy's poison or your turn's end kills one.
- The card relic check no longer reports an egg as wrong when a card reward's card came already upgraded: the egg upgrades it as it's offered, and has nothing left to change as the card joins your deck. The tags and icons shown were right.
- The intent check no longer reports a mismatch after an extra turn: the enemies had no turn, so each still holds the move it was about to make.
- Flak Cannon exhausts and hits for every Status in your hand, draw pile and discard pile in the prediction, as in the game, where it counted no more than the cards left in your hand: its damage, kills, exhaust tabs and Play Preview were too low, or missing with only Statuses in hand. A Status Joss Paper draws partway is exhausted too.
- Timber's hit on every enemy after a kill has your Vigor too, as in the game, where both hits are one attack: the prediction spent it on the first.
- Against the Queen, a Sly card you discard while Chains of Binding refuses it (a Bound card, once you've played a Bound card this turn) no longer counts as played: its energy, block and draws, and the relics its play would set off (Intimidating Helmet), were predicted and didn't happen. The cards you draw are Bound in the prediction as the game binds them.
- Multiplayer: while a teammate has Stampede or Simpleton, Incoming Damage, Teammate Incoming Damage, the Death Skull, lethal tags and Play Preview no longer show `?` (a skull with 0–100% on a turn nothing could kill you). Each card their hand could hold, as you know their cards, is followed with its targets: where none of them changes what happens to you, it's certain; where one does, its chance is a range (0–33%), and hovering Incoming Damage says what differs. A `?` stays only where they may hold a card only they know of, or one that reads which other cards they hold.
- The forecast check holds what was on screen on such turns to what happened, and every card their hand really held to the ones followed.
- A card Stampede or Simpleton picks while no enemy can be hit (the Test Subject between two of its lives) is no longer `?` ("its play isn't simulated"): it leaves the hand unplayed, as in the game.
- The play check no longer reports Kusarigama, Vigor, Stretch or Gigantification as having done nothing on a play that wins the fight at the enemy you aimed at, where its tag was for another enemy. The tags were right.
- Kusarigama and Obsidian Vice flash in the prediction only where an enemy is left to hit, as in the game.
- The card reward check no longer reports a wrong tag when you take another reward right after the card you pick (the card a Thieving Hopper stole, given back): the tags were right.
- An error report's long parts (the board a prediction started from, the mod's log) reach us whole, where they were cut at 16 KB, so more reports can be replayed.
- No hitch as a potion that plays or gives cards finishes (Distilled Chaos): the check of its outcome is worked out in the background, as a card's already was, and so are the last few checks that weren't.
- The card reward check tells two card rewards apart when the second opens as the first closes, and checks a pick as its reward closes, not a moment later, so a card or gold taken next isn't counted with it.
- The potion tags' check covers each of two potions drunk within a second, where the second took the first one's place.
- Fewer isolated slow frames: with a potion that gives cards or powers, as the board changes; and as a card is first inspected at an event or a reward.
- A card that plays cards off your draw pile with a choice among them (Lost Lute playing Wah Ki) no longer keeps a processor core busy for up to a minute in the background: the same prediction is ready in a couple of seconds.
- With Sword Sage played, a Sovereign Blade Stampede plays as your turn ends hits its extra time in the prediction, as in the game, and one made during a play has Sword Sage's replays; a Basic Strike or Defend made into the fight with Ghost Seed is Ethereal, and exhausts as your turn ends.
- When you make a Soul with Soulbound on a teammate (or they do, with it on you), the Souls it adds to the draw pile are in the prediction, with what making them sets off (Pillar of Creation's block).
- Intent Forecast's later turns come after an extra turn when one is coming (The Hanged Man, Ambergris, Pael's Eye): what your side does as that turn starts and ends is counted, and a move or stun at an enemy's HP threshold is no longer given as certain with a turn of yours still to play.
- Intent Forecast: when an enemy is certain to die before your next turn (its Poison, its Doom, your Thorns), the others' later turns are the ones they have without it: the Living Shield's Smash once its last ally is gone (its forecast ended there), a Corpse Slug stunned by Ravenous and hitting harder after. The dying enemy's own later turns still show as if it lived.
- Intent Forecast with History Course: the Attack it plays again as your next turn starts is counted in the enemies' later turns (Neutralize's Weak on the next hit), where their damage was shown as things stand now. A teammate's too, and the one Stampede plays from your hand as your turn ends. After an Attack of Osty's, or one that exhausts, discards or gives a debuff by a number not known yet (Misery), it's as before.
- Intent Forecast: after a stun that names no next move, an enemy goes on from the move it was stunned out of, as in the game, where the forecast went on to the one after it.
- The intent check compares more of its projected moves with the game: those of the enemies left when one dies on your turn, and turns with Aggression, or a card exhausted or made as your turn starts, that it left out for a relic or power that couldn't react (your Juggernaut to a Living Shield's block on its Turret Operators, or to what a teammate's relics do).
- The forecast check covers a turn an extra turn follows (The Hanged Man, Ambergris, Pael's Eye): what your turn's end did to each player and enemy, where it was left out. A teammate's extra turn is seen too.
- Multiplayer: a potion thrown at a teammate that acts on their cards (Blessing of the Forge, Gambler's Brew, Skill Potion, Bottled Potential, King's Courage and most others) no longer shows `?`: what it does to you, the enemies and them is followed by how many cards they hold. Distilled Chaos still does, and Gambler's Brew where they have a Sly card.
- Multiplayer: a card a teammate's Stampede or Simpleton plays that reaches every player reaches you in the prediction (Rally's block, Yoga, Plot, One for All, Glimpse Beyond, Blade Symphony), where it gave you nothing.
- Multiplayer: fewer `?` with a teammate's Stampede or Simpleton: a card that counts or takes the cards of their hand or draw pile (Fiend Fire, Second Wind, Precise Cut, Mind Blast), a hand upgraded or made cheaper this turn, and a card aimed at a teammate (Lift, Believe in You), which goes to a living player at random. Your own Simpleton playing one is followed too.
- Multiplayer: with Hammer Time, a Forge gives every other player their Sovereign Blade in the prediction.
- Your block from Frost is doubled by Shadowmeld in the prediction, and Monologue's Strength is taken back as your turn ends.
- Killing the enemy that cast Dampen no longer shows `?` with an Ethereal card in hand that its lost upgrade doesn't change (Defile), or with Stampede.
- The play check compares the creatures an enemy's death brings in during your play (Infested's Wrigglers, the next Axebot, Surprise's gremlins) with the game: their number, slots, HP, block and powers.
- A hit that deals 0 damage still counts as a hit, as in the game: Body Slam with no block takes Thorns' damage, and sets off Curl Up and Personal Hive.
- An attack with no hits (Finisher as your first Attack of the turn, an X-cost Attack at 0 energy) uses up Vigor and Gigantification in the prediction, as in the game.
- Omnislice and Rain Shot deal the other enemies what the first one really took (less where Buffer or a damage cap took some), after everything the first hit set off.
- Timber and Echoing Slash hit again only for the kills their own hits made, not for one The Gambit made.
- Cascade, The Devil, Distilled Chaos and Lost Lute take every card they'll play off your draw pile before playing the first, as in the game: draws and shuffles on the way no longer find those cards.
- Brace's block is counted once for each energy spent, with whatever reacts each time.
- Heirloom Hammer, Dual Wield and Nightmare predict nothing made when your hand has no card for them to pick.
- A Shiv or another card that exhausts itself isn't counted as exhausted when Feral sends it back to your hand (Feel No Pain, Dark Embrace, Charon's Ashes).
- A card a relic or power makes, or Feral sends back, goes to your discard pile in the prediction when your hand is full.
- Automation counts its 10 draws from the moment you play it: with Game Piece, it no longer predicts its energy at once.
- Secret Weapon and Secret Technique played twice (Throwing Axe, Burst, Duplication, Echo Form) take a second card only where your draw pile has another they can take.
- Fiend Fire's and Flak Cannon's hits count Thumbscrew's extra one.
- When Ruined Helmet doubles a temporary Strength gain, the extra Strength stays when your turn ends, as in the game; the prediction took all of it back.
- Intent Forecast: a stunned enemy goes on to the move its stun names wherever the damage came from (Ceremonial Beast taken past Plow, or Terror Eel past Shriek, by its poison), and damage as your next turn starts (Mercury Hourglass, Mr Struggles) that stuns one replaces the move the forecast showed.
- Intent Forecast no longer shows `?` for a whole fight with Runic Capacitor, or against the Queen while You Are Mine is on you.
- Intent Forecast: hits that come after Osty dies count as hits on you (a Fossil Stalker's Suck), and your Thorns' damage to a Fossil Stalker no longer gives it Strength.
- When poison kills one half of the Kaiser Crab, the other's Crab Rage block is there on its turn in the prediction. The Test Subject killed by poison comes back that same turn, and killed by your Thorns in the middle of its attack with Gremlin Horn no longer leaves you without predictions.
- No Escape played twice (Throwing Axe, Burst, Duplication, Echo Form) counts the Doom its first play gave: it was 5 too low.
- Hellraiser: Scrape no longer discards a Strike that already played itself from your hand a second time, Strikes shuffled in from your discard pile go back there once played (Reboot), and a Strike drawn as you play Hellraiser (Game Piece) plays itself.
- The Devil+ with Burst, Duplication, Echo Form or Throwing Axe plays each card as often as the game does, where the prediction played it once more.
- Drum of Battle's energy counts when Hex exhausts it as your turn ends.
- End of Days: what the first death gives (Gremlin Horn, Compost) is counted when the last one ends the fight, and no more cards are drawn once a draw has won it (Speedster, Hellraiser).

#### Changed
- Faster on every change of the board, so Incoming Damage and the card tabs take less of the frame a card is played on: what a card costs, its keywords, how often it plays and which enemies can be hit are asked of the game once each time the board changes, not for every card at every enemy, and reading the board makes a quarter of the garbage it did. It matters most in multiplayer with a teammate's Stampede, and with your own Simpleton. More of the work a launch's first fight did on its first frame is done while the game loads.
- An error report about a slow frame says what held the frame up (a memory clean-up, another program taking the processor) where it wasn't the mod's own work.

### Main Saves 1.0.30
#### Changed
- Shared code: an error report's long parts are sent in pieces, so none is cut, and one about a slow frame says what held the frame up. No change in Main Saves.

### Spire QoL 2.2.2
Cards a play makes go where the game puts them (your discard or draw pile), and Ethereal copies exhaust as your turn ends. Intent Forecast follows more of the turns ahead (Tormentous Collar, Infinite Blades' and Ninja Scroll's Shivs, Toasty Mittens, stuns, the Minion on Fabricator's bots and Ovicopter's eggs). On the game's main branch, predictions are no longer worked out again on every frame while you hold cards. The mod's checks report far fewer false mismatches, and a long play (The Devil playing seven cards) no longer holds up the game.

#### Fixed
- Intent Forecast: with Tormentous Collar, the later turns of a fight no longer show `?` for its Weak, which goes on as a fight's first turn starts in an elite fight only (its test of the room is now read).
- The intent check no longer reports a mismatch when a power that goes as your turn starts (Conductor's Baton's) changed an enemy's intent for the moment its move was rolled: the intent is now held to the Intent Forecast's number as your turn's play begins, where you see it. A report's combat history no longer goes missing when the game can't describe one of its entries (a potion drunk at a player).
- Intent Forecast: the Shivs Infinite Blades and Ninja Scroll make as your turn starts, and the energy Energy Next Turn and Radiance give then, are followed in the later turns (Arsenal's Strength for each Shiv counts), where the forecast went past them; the forecast check no longer counts Speedster as hearing your hand's draw, which it skips, nor Cacophony where it's more than 10 draws from its hit (a hand draws 10 at most), a power that reacts only to its own changes hears them by the power whose code made them, not by what started the chain, and Book of Five Rings, Lucky Fysh, Bing Bong and Darkstone Periapt, which act on cards added to your deck, don't hear a draw.
- A card that kills the Waterfall Giant (which comes back about to blow) no longer fails its prediction: its tabs and Play Preview show, and the Giant's attack intent shows no hit after the play, where the card showed nothing.
- On the game's main branch, a fight's predictions are no longer worked out again on every frame while you hold cards: the quick check of whether the board changed read two lists of a card's keywords only the beta branch keeps, failed, and so never found the board unchanged.
- On the game's main branch, the cards Run Reminders reads a card reward can offer are filtered for the run's number of players, as the game filters them, where they weren't filtered at all (the game names its filter differently there).
- Burning Sticks' copy of an Ethereal Skill, and Juggling's copies of an Ethereal Attack, are Ethereal in the prediction, as in the game: they exhaust as your turn ends, so Feel No Pain's block, Dark Embrace's draw and Charon's Ashes' damage for them show, where the copy was predicted to stay in your hand.
- A card a play makes into your discard or draw pile is in that pile in the prediction, as in the game: Anger's, Undeath's, Adaptive Strike's and Outrage's copies, Overclock's Burn, Dirge's and Severance's Souls and the rest go where the game puts them (your discard pile, or a random spot in your draw pile), so a later draw that shuffles your discard pile in, or reaches into your draw pile, finds them; one rolled at random shows `?` when drawn.
- The play check no longer reports Show Off coming off you after the attack of the card that shot its arrow ends without a kill: that is its own rule.
- With Burning Sticks unused, the Ethereal copy Music Box or Juggling makes no longer leaves the end of your turn `?`: the copy is known to be the card it copies (an Attack, which Burning Sticks doesn't copy) as it exhausts.
- The Waterfall Giant coming back about to blow gets its new max HP in the simulation, as in the game (its HP was set and its max left as it was).
- Juggling's copies of a Hexed Attack, and Burning Sticks' copy of a Hexed Skill, are Ethereal only while Hex stays, as in the game: with Hex's caster killed before your turn ends, they stay in your hand in the prediction, where they exhausted (Feel No Pain's block, Dark Embrace's draw, Charon's Ashes' damage).
- A card an auto-play can't play (Sloth or another limit refusing it, or no enemy left to aim at) goes into your discard pile in the prediction, as in the game: a later draw that shuffles your discard pile in counts it, and Regret counts one card fewer in your hand as your turn ends after Stampede picks a card it can't play. One that exhausts itself, or Havoc's card, is exhausted instead, as in the game: Feel No Pain's block, Dark Embrace's draw and Charon's Ashes' damage for it show, where it showed `?` (or, for Havoc's card and a card Cascade or The Devil plays, went to your discard pile).
- The forecast check no longer reports a mismatch when a card played for you as your turn ends (Stampede's, Simpleton's) or during a play (Hellraiser's, The Fool's, Cascade's) couldn't play, being Unplayable or having no enemy to aim at: the game doesn't count it as played, and now neither does the prediction. A card from your hand played at the play's target with no play built there shows `?`, where it went to your discard pile unplayed (the game plays it there).
- The play check no longer reports a mismatch when a card played for you during a play (The Fool's, Cho Chorus's, Havoc's, Cascade's and the rest) had no enemy it could hit: the game doesn't count it as played, and the check now passes it over, as it did a card Sloth or another limit refuses.
- After Havoc exhausts a card it couldn't play, Eidolon's or Knife Trap's play of that card the same turn predicts it exhausted again, as in the game (Havoc's mark to exhaust it stays on the card until your turn ends), so Feel No Pain's block, Dark Embrace's draw and Charon's Ashes' damage for it show, where it was predicted to go to your discard pile.
- The settings menu's Ki Verse row says it plays your Wah and Cho cards twice, as v0.115.0 changed it, where it named Ki cards too (its tabs already followed the game).
- Intent Forecast: where an enemy's move rules can't be read, a stun it takes in a later projected turn no longer leaves the turns after it counting the moves it would have made unstunned (what they gave the other enemies, a buff's Strength on a later attack): from its next move on they show `?`.
- Killing an enemy whose death brings others in (the Phrog Parasite's Wrigglers, the next Axebot, Surprise's gremlins) with Gremlin Horn gives its energy and draw in the prediction, as in the game, where the fight was taken as over before they came in and the horn gave nothing; No Draw's tab shows where it stops that draw. The same holds for any relic or power of yours that acts on a death.
- The play check no longer reports the cost of a card played during the play (a Sly card a discard plays) going back up as unexplained: its "this turn or until played" cost (Bullet Time's, Bookmark's) comes off as its play ends, as the played card's does.
- Whistle on the Waterfall Giant about to blow, or a stun on an enemy already stunned this turn (Imbalanced, Plow, Shriek, a Slumbering Beetle waking), no longer predicts a stun the game doesn't make: the game stuns only an enemy whose next move isn't one it must make first, so the Giant makes its move and the first stun stands (a Slumbering Beetle stunned before it wakes keeps its Plating).
- A stun on a creature that just joined the fight (a Wriggler, the next Axebot, a summoned minion) is predicted, as on any other enemy, where it showed `?`.
- In a fight of more than one player, the Ceremonial Beast's Stamp shows the Plow it gives itself as it lands (scaled for the players, as the game scales it), where intent details and the Intent Forecast showed the amount for one player.
- Intent Forecast: an enemy's moves that depend on whether a teammate's next move is a certain one (the Queen's) are known after a stun: a stunned enemy's next move is its stunned one, where it was unknown.
- What a relic or power sets off on an enemy's death before the creatures that death brings in join (Gremlin Horn's draw on the Phrog Parasite's death, the Speedster hit it sets off, another enemy that hit kills) happens before they join in the prediction too, as in the game: the Wrigglers come in untouched, where the hit was predicted to land on them.
- Intent Forecast: a stun in a later turn (a Lightning orb or Parrying Shield as your turn ends) on an enemy whose next move is one it must make first (the Waterfall Giant's About to Blow, a Decimillipede segment's Reattach) no longer takes that move away, as in the game; where the forecast no longer knows such an enemy's next move, what follows the stun shows `?`.
- Intent Forecast: a later Lay Eggs shows the Ovicopter's Minion where an egg finds a free slot in that turn (as the forecast lays them), and none where every slot is taken then, where it showed `Minion ?`. It stays `?` where an egg or another creature may die before that turn in a way the forecast doesn't follow (poisoned or Doomed, or both together: Doom 7 on an egg that later poison ticks take to 7), since its death could free a slot.
- Fabricator's Fabricate and Fabricating Strike show the Minion each bot they make gets, among the powers on their intent, as Ovicopter's Lay Eggs shows its eggs' Minion, where they showed none.
- With a character or cards from another mod whose cards carry a tag the game doesn't name, cards no longer fail their prediction (their tabs, Play Preview and the play check): that tag is left out, as a tag the simulator doesn't know is, where it stopped every simulation of the card with an error.
- Intent Forecast: the Fabricator's Fabricate in a later turn shows the Minion each bot gets, and the Spectral Knight's Hex its amount, where they showed `?`: what decides them holds whenever the move is made. On the game's main branch, Fabricating Strike's Minion and the Ceremonial Beast's Plow Strength show too.
- The event check no longer reports a potion you threw away or drank on the reward screen an event offers (Potion Courier's Foul Potions) as one the option took.
- The checks no longer report mismatches in a fight whose state went back to an earlier point (its round lower than before, its history shorter, or the fight made anew without leaving it, as another mod's rewind or restart does): the forecast, intent, play and potion checks stop for the rest of that fight and count what they didn't check. The same goes for a run restored through the menu to an earlier point (its floor or its fights won lower than before, or the run going on after it ended): the card reward, event, shop and rest checks and the fights' checks stop until the run passes the furthest floor it had reached, and count what they didn't check. The game's own continue from the menu is still checked.
- Intent Forecast: a later turn whose move, roll or effect tests an enemy's HP, whether an enemy lives, or how many enemies are left (a Lightning orb's hit, Magic Bomb's blast while its caster lives) shows `?` where poison, Doom or another loss the forecast doesn't follow could change the answer by then, where it showed the answer as the board stands now; the same for a later attack or orb at the enemy with the least HP. A move's test of whether its own enemy lives (the Fabricator's after its own attack) reads it alive, as the forecast shows what an enemy does while it lives.
- The play check no longer reports a shot's Impaled as unexplained when Explosive Arrows kills the target it impaled (Impaled comes off the dead target in the same play).
- With Proc Tags off, the play check no longer counts each play as not fully checked because no tabs were drawn in your hand: there are none to compare, and the play itself is still checked.
- Cards from another mod whose code names a card play differently from the game's cards (a power applied to the card's target) get their tabs and Play Preview, where they showed `?`.
- Cards, powers and relics from another mod whose code names a hook's parameters differently from the game's (who was hit and who hit, an amount, a card play in a card that isn't written as an async method or that uses it inside a lambda) are read as the game's own code is: their tabs, Play Preview and Incoming Damage show, where they showed `?`.
- With Toasty Mittens, Intent Forecast's later turns go on past your next turn's start, with the Strength it gives you, where they ended at the card it has you exhaust.
- The check of Intent Forecast's later turns counts a turn as not checked where something on the board reacts to what the forecast goes past (Charon's Ashes to the card Toasty Mittens has you exhaust, Arsenal to Infinite Blades' Shivs, Cacophony to your hand's draw), where it held the forecast to a turn it didn't follow.
- The play check holds a play to the cards it auto-played, and to your picks inside it, even where working that out takes longer than a frame (The Devil playing seven cards), once it's done, where it counted the play's predicted tags, counts and state after it as not checked.
- The play check no longer holds up the game for a moment after a long play (The Devil playing seven cards): the simulations it compares the board after the play with run in the background, as the card's own prediction does, and the play is checked once they're done.
- The check of Intent Forecast's later turns no longer counts a turn as not checked for Hex on you at your hand's draw: the cards you draw are already in the fight, and Hex reacts only to a card entering it.

#### Changed
- Every play check report carries the simulator's start state and the card's play at the enemy it was played at, so a report about a missing or wrong tab can be replayed offline, as forecast reports can.
- The forecast check holds the powers an enemy's move gives a creature it makes (the Fabricator's bots' Minion) to what Intent Details showed, as it holds the move's other powers, and Intent Details reads the block a move gives in the enemy's own methods it calls, as it reads its powers.

### Main Saves 1.0.29
#### Changed
- Shared code: the game members the mods reach by name are read from one table that holds on both game branches. No change in Main Saves.

### Spire QoL 2.2.1
Game v0.115.0 covered: its melodies, Dislike You and the cards and powers it changed are read from its code. More of what happens as your turn ends is followed (your hand going to your discard pile, Dark Embrace's draws, Simpleton and Stampede, Encore), and the game's hand card numbers no longer hide behind the tabs.

#### Fixed
- With the game's hand card count option on (the numbers above the cards in your hand), the number of a card showing a tab is raised above its tabs instead of hidden behind them; a card with no tab keeps its number where the game puts it.
- In a Dread run's fights, and with the Murderous modifier, a creature that joins the fight (the next Axebot, Infested's Wrigglers, the gremlins Surprise brings, Fabricator's bots, Fogmog's Eye) no longer makes everything after it `?`: it joins with the power the act's dominion or the modifier gives it (Kaiser Crab's dominion: Plating 7; Test Subject's and Murderous: Strength 3; Ceremonial Beast's: Ritual 1; Vantom's: Slippery 1; Waterfall Giant's: Explosive, unless it's a Minion as it joins, of the amount its encounter sets: 3 with several monsters, else 4 in a weak fight, 7 in an elite one, 5), and the other dominions give it nothing.
- The coverage check reviews the run's modifiers and the Dread acts' dominions, which it had left out.
- With Fiddle, the end of your turn no longer draws Dark Embrace's cards for the Ethereal cards that exhausted (Fiddle stops them in the game), so what those draws would set off no longer shows in the enemy turn.
- No Draw comes off at the end of your turn in the prediction, as in the game: a Dark Embrace you got after No Draw draws for the Ethereal cards that exhaust then (one you had before it is still stopped). A Battle Trance played twice in one play (replayed) draws only once, its second draw stopped by the No Draw its first play gave.
- Scrape discarding a Sly card it drew now plays that card, as the game does, where it showed `?`; and the cards Scrape discards join your discard pile in the prediction, where they had been left out of it.
- Ki Chant's prediction takes the cards it looks at out of your draw pile: the one you pick goes into your hand and the rest into your discard pile, so later draws in the same prediction (a replay of it, a draw after it) and the piles' counts are right. With a short draw pile, the cards in it are always among those it looks at, as in the game.
- Dark Embrace's draws at the end of your turn find the room your Ethereal cards and the cards acting in your hand (Burn, Regret...) leave as they go, as in the game: with a full hand they draw, where the prediction had them stopped.
- Blur and Sturdy Clamp are read from the game's code: the block each keeps as your next turn starts (all of it with Blur, 10 at most with Sturdy Clamp, as the game keeps it), and a card that gives you Blur gives it in its prediction.
- Your hand goes to your discard pile at the end of your turn in the prediction, before Dark Embrace's and Joss Paper's draws there, as in the game: those draws find the room it leaves, and one that shuffles your discard pile back in shows `?` (it holds your hand's cards), where it drew from a pile missing them. Runic Pyramid, Well-Laid Plans and Retain Hand keep your hand; the cards with Retain (and a card Snap gives Retain) may stay, and a draw that depends on how many did shows `?`.
- Copies of Make It So (or another card that comes back from your exhaust pile) exhausted with your whole hand, which differ (one enchanted, one not), coming back to a full hand show `?`, as which went into the pile first isn't known; they were shown as if it were. A card Eidolon or Knife Trap plays from your exhaust pile lands in your discard pile as the card it is there, so Make It So's return finds it.
- With Encore on you, a card played for you (Cascade, Hellraiser, Stampede...) once its plays are used up goes to your discard pile unplayed in the prediction, as in the game, where it was shown played.
- A Parafright or Eye with Teeth you kill is shown reviving at full HP in the enemy turn, as the game revives it, where it stayed dead; one already dead on the board heals back too. A teammate dying beside one keeps their buffs, as in the game.
- Equilibrium, Expertise, Salvo, Ki Rest, Convergence, Well-Laid Plans and Stable Serum give their Retain Hand or Well-Laid Plans in their prediction, which keeps your hand as your turn ends.
- The cards you draw or get during your turn stay in your hand at its end in the prediction only if they have Retain, as in the game: a draw at the end of your turn (Dark Embrace's, Centennial Puzzle's) with a hand near ten no longer shows `?` for cards that go to your discard pile.
- No Draw's tag (Battle Trance) comes from its prediction like every other proc tag: it shows the aim marker where only some targets would draw, and the play check holds the play to it.
- Hellraiser is read from the game's code: with every enemy you could hit showing infinite HP (Hardened Shell spent, Waterfall Giant about to blow), the 10th Strike you draw in a turn stays in your hand in the prediction, as in the game, where it was shown played; and playing the Hellraiser card shows the Strikes it then draws that turn playing themselves.
- Phantom Blades' Retain on your Shivs, and the Retain an upgrade gives Dredge, Scrawl and the other cards whose upgrade adds it, count as cards that may stay in your hand at the end of your turn in the prediction: a draw there that the room they leave decides shows `?` where it counted them gone.
- The play check reports a No Draw play whose every outcome stopped a draw but showed no tag (it passed any play where No Draw stopped one), and asks a relic's or power's own code whether a random hit or kill could have set it off, where it went by a list of names.
- The play check holds a draw No Draw stopped during the card a hand choice plays (Decisions, Decisions) to that card's own prediction, and one before it to the played card's, where a stop the earlier part might make excused one the later part's prediction never had.
- Ki Chant with a short draw pile: Stratagem's pick as it shuffles may take one of the cards Ki Chant then puts back on top (the pick shows your pile unordered), and Biiig Hug's Soot never lands among them, as in the game, so the cards Ki Chant looks at have their right chances.
- Against Magi Knight, a play that kills the last one that cast Dampen on you no longer shows `?` just because Dampen gives your cards their upgrades back as it goes: the prediction follows it, and stays `?` only where the card being played is one it gives an upgrade back to, or where something later in the turn reads a card it may have upgraded (an Ethereal card or a Burn in your hand, a card Stampede could play, a card drawn from your piles).
- Cards made into a full hand go to your discard pile in the prediction whatever the play makes: each kind Brighten Up makes (its Sadness and its Joy) as itself, and a card rolled at random as one whose kind isn't known, so a draw that may take it later shows `?` where the pile had been a card short. Brighten Up's and Self-Deprecate's Sadness in your hand are followed too, so Stampede's and Simpleton's picks after them no longer show `?`.
- Reboot played twice (Echo Form, Burst...) puts the cards its first play drew into your draw pile on its second play, as the game does, where it put your earlier hand in again.
- An enchantment a game update changes so the simulator can't run its code makes its card's predictions `?`, where its effect was left out without a word.
- Co-op: a teammate's draws (Huddle Up, Constellation, potions drunk on them) are bounded by their hand and piles as the play goes, so a replayed Huddle Up no longer draws for them twice into a hand the first play filled, and their draw pile running out shuffles their discard pile in where it does in the game.
- Co-op: while a teammate has Stampede or Simpleton and cards in hand, Incoming Damage (yours and theirs), the Death Skull and lethal tags show `?` for what their end-of-turn pick could do, where they showed the turn as if it played nothing; with Count teammates' hands on, every card it could pick is followed, as before.
- Drum of Battle exhausted by another card gives its energy after Dark Embrace's draw for it, as in the game: a Void that draw takes at 0 energy no longer takes one of the Drum's. Several cards exhausted at once each set off their own reactions in turn; where the prediction doesn't know their order (Fiend Fire on your hand) and a Void's energy loss would come out differently, it shows `?`.
- Playing Simpleton with no Simpleton on you yet: a card drawn before its picks as your turn ends (by its first pick, or by Stampede's play before it) is among the cards those picks can take, as in the game, where a drawn card that isn't an Attack was left out of them.
- Stack played later in a prediction than the board (Simpleton's pick of it as your turn ends, a card that plays it from a pile) gains the cards in your discard pile then, as the game does, where it gained what the pile held before your plays.
- Apotheosis (or another card that upgrades every card in your hand or exhaust pile) with Howl from Beyond there: the prediction plays Howl from Beyond+ as your turn ends, where it showed `?`. A teammate's I Am Invincible alone in their draw pile, upgraded the same way, gains its upgraded block; one already upgraded is no longer `?` when random cards there are upgraded.
- Eidolon and Knife Trap played after Burning Pact, True Grit, Fiend Fire, Cleanse or Havoc exhausted a card in the same prediction (a replay, Stampede's pick at the end of your turn) play that card from your exhaust pile, where they showed `?`.
- The Fool or Cho Chorus playing a Make It So, Right Hand Hand or Whistling Arrows from your hand: the card's own return to your hand later in the prediction is followed from where its play sent it, where it showed `?`.
- A card made into your hand that gives energy as it's exhausted (Drum of Battle) gives it when your hand is exhausted later in the prediction.
- With Hex on you, a card made during the prediction (Blade Dance's Shivs, a random card a play makes) is Hexed as it enters the fight, as in the game: it's Ethereal, so it exhausts as your turn ends, with what that sets off (Feel No Pain's block, Dark Embrace's draws, Charon's Ashes' damage), where the prediction kept it in your hand. A Power made with Galvanic on, a Skill made with Vital Spark on, plays afflicted in the prediction the same way.
- With Eidolon or Knife Trap in your hand, a Make It So coming back to your hand from your exhaust pile, or a Howl from Beyond playing itself from there as your turn ends, leaves that pile in the prediction, so Eidolon or Knife Trap played later in it no longer shows `?`.
- Apotheosis (or another card that upgrades every card in your exhaust pile) before Eidolon or Knife Trap in the same prediction: the cards they play from there play as their upgraded copies, where they showed `?`.
- Kingly Kick drawn during a prediction costs 1 less, as the game makes it, read from the game's code: Simpleton's pick at the end of your turn, Mummified Hand's free card and Scrape's test of what it drew use its lowered cost, where they showed `?`.
- With both Simpleton and Stampede on you, the one you got first picks first as your turn ends, as in the game, where Stampede's pick always came first: Simpleton playing your only Attack leaves Stampede nothing to play. A Simpleton or Stampede you get during those picks doesn't pick that turn, as in the game, and Simpleton playing a Simpleton card picks once more, as in the game, where it stopped.
- Once a fight is won as your turn ends (by Stampede's or Simpleton's pick, Howl from Beyond, or the card you played), the picks still due and I Am Invincible no longer play in the prediction, as in the game: no block from a Skill Simpleton would have picked, and no `?` for a teammate's pick the game never makes.
- The enemy turn's check no longer reports a turn ended by a card's own play (Void Form) with Afterimage on you one block short: it holds the forecast from the board as that play finishes, Afterimage's block included, where it took the board from partway through the play.
- The play check no longer reports Phantom Blades' Retain on your Shivs as a change nothing explains: a power the play applies explains what its code changes.
- Game v0.115.0's melodies: you hold a melody from the play that gains it until you lose them all (Steady Cadence), and Song Path, Violent Chord, Tune, Motif and Lost Lute show on a play that gains you one you don't hold; Rhythm Strike, Melodic Shot, Harmonic Shield, Steady Cadence, Coda and Cho Limbs count the melodies you hold. Violent Chord's damage goes to one random enemy and Tune gives you Aim, as v0.115.0 changed them.
- On v0.115.0, Lullaby and Conductor's Baton pay on the play that completes your Wah, Cho and Ki melodies once for each completion, so again once you've lost them (Steady Cadence) and completed them again the same turn, read from their code: their tabs show on that play, where they showed once a turn.
- On v0.115.0, Dislike You comes off its enemy once the first powered arrow attack from a card aimed at that enemy alone is over, every hit of it raised first, read from its code: arrow damage to that enemy is predicted where it showed `?`, and an arrow attack at every enemy leaves it on.
- Compost gives its energy on every death, your side's too, Yah its energy for every arrow of yours knocked loose, Ki Verse lasts until its replays are used, Tainted comes off as its owner's next turn starts, Suck no longer counts a hit Osty took for you, and Fabricator adds no bot once its own Fabricating Strike's hit back kills it, as v0.115.0 changed them. Optimism's draw (its Cards for each Sadness it exhausts) is followed, where replaying it showed `?`.
- On v0.115.0, your Buffer taken by an enemy's explosion (or your hit back) as a hit is dealt leaves that hit to meet no Buffer in Incoming Damage, as the game now orders it.
- The enemy turn's check holds the poison an enemy with Hard to Kill or Hardened Shell is about to take to v0.115.0's preview, which caps each tick there.
- Predictions take a little less memory (about 3% on the busiest boards).
- On v0.115.0, killed by an enemy's Thorns during Echoing Slash, Omnislice, Rain Shot or Timber, your powers come off at once, as the game takes them (those cards' hits aren't an attack the game marks as yours), so your Vigor no longer raises their later hits on the other enemies in the prediction.
- A fight's first frame no longer reads the game's code for the cards in your piles (the powers their plays apply, the cards they make) and the enemies' own counters while you wait: it's read as the mod loads, as the rest of that code is.
- Run Reminders: Large Capsule's cards are your character's Basic Strike and Defend, the ones it adds, where it counted every card of your pool (and the Ironclad's Strike and Defend for every character), so a card relic's icon and chance on it go by those two.
- Run Reminders: Archaic Tooth's cards are the ones it can turn your starter card into (Break, Suppress, Protector, Meteor Shower, Quadcast, Divine Shot, or Doubt), no longer the starter cards themselves.

#### Changed
- Game v0.115.0 (beta) support.
- Stampede and Simpleton are read from the game's code: their end-of-turn picks from your hand, each as many times as its amount as it picks, before I Am Invincible and Howl from Beyond. The predictions show the same picks as before.
- The play check holds the damage of a play that won the fight to its tags (to the enemies and to you), reading the hits the game leaves out of the fight's log from the killing hit on, where it skipped a shortfall.
- In multiplayer, the play and potion checks hold a play or potion during whose choice a teammate's play ran (Wah Ki, Ki Chant, Colorless Potion) to what it did alone, with what the teammate's play did taken back out of the state it left, where they had skipped it.
- The play check holds a play that auto-played cards at random (Havoc, The Devil, Uproar, Catastrophe, Beat Down, The Fool, a Sly card a discard took) to the cards the game played, each at the enemy it was aimed at, where it had skipped such plays: their tags, block, damage, lethal chance, Play Preview and the state after the play are checked. Nothing shown changes.
- Slither is read from the game's code: its random cost, 0 to 3, on its card as you draw it, rolled where the game rolls it (after Snecko Eye's Confused). The predictions show the same chances as before.
- Lizard Tail is read from the game's code: whether it saves you at 0 HP, its heal of half your max HP and its use, as the game asks it after Fairy in a Bottle. Incoming Damage shows the same revive as before.
- The enemy turn's check holds a turn whose forecast was still being worked out as you ended it (the board changed on its last frame) to that forecast once it's done, where it skipped the turn. Nothing shown changes.
- Co-op: the enemy turn's check and the Intent Forecast's check hold a turn where a teammate's Stampede or Simpleton played a card as the turn ended to the card it played, as with yours, where they skipped the teammate's HP and the turn's intents. Nothing shown changes.
- The report a stalled game preload sends (its asset loading unfinished after 30 seconds, a black screen at a run's start) names the assets it was stuck on with each one's load status, the next ones waiting and the preloads queued behind it, where it only counted them. Nothing shown changes.

### Spire QoL 2.2.0
More of the game is read from its own code: cards that count the board as they play, the random cards relics and powers make, and the creatures that join a fight. Long searches (The Fool, The Devil) no longer freeze the game.

#### Added
- Potion Tags: a crossed discard pile tag under a potion that gives you cards (Colorless, Attack, Skill and Power Potion, Bottled Song, Pot of Ghouls, Liquid Memories...) when your hand is too full for some of them, which the game sends to your discard pile instead; with how many you don't get (`-2`) when some fit, the cross alone when none do. Its own switch, Hand full, under Potion Tags.

#### Changed
- Sovereign Blade: Sword Sage's replays show as the replay tag (`2×`) alone; Sword Sage no longer puts a tag of its own on the Blade.
- Map and Event Reminders read more from the game's code: a relic's heal as you enter a room, and the cards Kaleidoscope, Scroll Boxes and card rewards can offer (a card relic's icon shows only when one of them is a card it acts on).
- Intent Forecast: shows only the moves it worked out from the enemy's rules, and nothing where it can't, instead of the moves as the board stood before your turn's end.
- Predictions take less time and memory: on four-player boards, with Stampede or Simpleton, with cards auto-played off your draw pile (The Devil, The Fool, Lost Lute), and against the Phrog Parasite.

#### Fixed
- No freeze of a couple of seconds after playing a card whose prediction is a long search (The Fool, The Devil); such a search stops at its limits and shows `?`, where it could run on in the background for minutes.
- Cards whose damage or block counts the board (Body Slam, Barrage, Rend, Precise Cut, Mirage, Unleash, Sacrifice, Helix Drill, Radiate, Rhythm Strike and others) count it as they play when played later in a prediction (Stampede's or Simpleton's pick, auto-played from a pile).
- The random cards relics and powers make as your turn starts (Crossbow, Call of the Void, Creative AI, Mythic Form, Hello World, Spectrum Shift, Orange Dough) are followed.
- Intent Forecast: follows more of your next turn's start (Rolling Boulder, Loop, Emotion Chip, Countdown, Sparkling Rouge and others), the creatures that join the fight (Fabricator's bots, Living Fog's Gas Bombs, Ovicopter's eggs, the Test Subject's respawn), and stuns on the turn the game makes them.
- Temporary Strength, Dexterity and Focus losses (Piercing Wail, Hyperbeam, Dark Shackles) are debuffs and wear off as the game does them, and Misery spreads them as it does.
- No crash when your Thorns kill the Test Subject in the middle of its attack; killing The Lost last no longer predicts your stolen Strength or Dexterity back.
- Fewer stutters: the game's start no longer waits for the mod, and less garbage on steady frames.
- Many fewer false reports from the mod's checks.

### Spire QoL 2.1.0
More of the game is read from its own code: dozens more cards, powers, relics and enemies, with what they do as before or now as the game does it. More than a hundred predictions that players' reports and the mod's own checks caught are fixed.

#### Added
- Red Skull: a crossed tag on a card or potion that heals you past half your max HP while its Strength is on (the heal takes the Strength back), with the chance when only some outcomes do.
- Relic Counters: rows for Red Skull and Meat on the Bone showing the HP you still need to lose to reach their threshold.

#### Changed
- Art of War, Ripple Basin, Pocketwatch, Pael's Tears and Pael's Eye: their crossed tags are judged on how your turn would end after the card, not on the card alone.
- A card whose effect the mod doesn't follow yet makes what it changes `?`, only where its own condition holds, instead of counting nothing.
- Intent Details and Intent Forecast: the buffs and debuffs a move applies sit in the intent's corner, larger and clear of its numbers.
- Multiplayer: hovering a teammate shows their Incoming Damage in place of yours, and while you're dead with a teammate playing on, yours shows nothing.
- A potion's Play Preview keeps what it worked out, as a card's does: pointing at it again shows it at once.
- Predictions take less time and memory: about half the time with random targets on a busy multiplayer board. Session summaries count the frames where the mod ran long.

#### Fixed
- Multiplayer deaths: a dead player is out of the fight as in the game (no hits land on them, their powers and relics stop), and a teammate's cover or guard goes with them.
- Kills and deaths happen in the game's order: an attack that kills every enemy ends the fight before what its hits set off, and what a death or hit sets off in the enemies' turn comes inside that move.
- Cards where you pick (Acrobatics, Survivor, Prepared, Glimmer, Thinking Ahead, Transfigure, Burning Pact and others) follow each card you could pick, and the cards you discard, exhaust or put on your draw pile go where the game sends them.
- Intent Forecast: temporary Strength and Dexterity wear off as their owner's turn ends (Piercing Wail, Flex Potion, Setup Strike), and Fossil Stalker, the Two-Tailed Rat, the Test Subject, Decimillipede, the Tough Egg, the Queen, the Bowlbug Rock, Knowledge Demon and Waterfall Giant follow their own code.
- Beetle Juice counts Shrink's 30% off the enemy's attack; Snecko Eye and Slither give drawn cards their random cost; Juggernaut's hit goes through Intangible; Drum of Battle, Wah Hammer, Whistling Arrows, Multi-Cast, Mourning Blow and Unsettling Lamp act as the game's code does.
- The Shuffle tag no longer shows a blank tab after the game unloads its art.
- Many fewer false reports from the mod's checks.

### Main Saves 1.0.28
#### Changed
- Shared code: a mirrored control's place on screen (Spire QoL's Rest Preview beside a character facing the fire). No change in Main Saves.

### Spire QoL 2.0.1
#### Changed
- The settings menu opens right away at the first launch, without waiting for the game to finish loading its art in the background.

#### Fixed
- Osty's attacks from Bone Shards, Fetch, Flatten, High Five, Poke, Rattle, Right Hand Hand, Sic 'Em, Snap and Sweeping Gaze were predicted to deal no damage: the lethal tag, the Play Preview and what follows from the hit (Reaper Form's Doom) count their damage again.
- A play that wins the fight no longer counts Right Hand Hand, Make It So or Whistling Arrows coming back to your hand: the game brings nothing back once the fight is over.
- Playing Beckon no longer counts its 6 HP at the end of your turn: Incoming Damage and the Play Preview leave it out once it's played.
- Intent Forecast: the Ceremonial Beast's next Plow counts the Strength its last Plow gave it.
- An attack on every enemy deals all its hits before anyone's death acts: killing The Lost with Hyperbeam no longer counts the Strength it gives back on the hits on the other enemies (the game gives it back after the attack). A hit that kills an enemy doesn't set off its own reactions (Personal Hive's Dazed, The Gambit).
- A card replayed by Echo Form whose damage grows with each play (Claw, Rampage, Maul, The Ball) hits for its grown damage on the replay; Thrash's replay shows `?`.
- Compact (and any card that transforms every status in your hand) no longer counts a Wither it turns into Fuel as hitting you at the end of your turn, and the Wither Aeonglass's Withering Presence gives you hits for the upgrades Aeonglass has given its Withers.
- Intent Forecast: an enemy you hit with Piercing Wail or Dark Shackles gets its Strength back for its next attack (it was forecast to stay weakened), and an Entomancer's Bees count the Strength its Pheromone Spit gave it. The same goes for every temporary Strength or Dexterity power (Flex Potion, Setup Strike, Helical Dart...): they wear off as their owner's turn ends.
- Intent Forecast: a later move that blocks shows its block on its defend intent, as the intent on screen does (not for The Forgotten, whose block grows with the Dexterity it steals). Its buff and debuff icons sit in the bottom-left corner too.
- After you kill the Test Subject, the fight goes on while it waits to come back: your plays, Incoming Damage and the end of your turn are predicted again (they were predicted as if the fight had ended).
- Droplet of Precognition and Liquid Memories drunk on yourself: the card you pick joins your hand in the predictions.
- Intent Details: buff and debuff icons sit in the bottom-left corner of their intent, where a status intent shows its count, so a number beside them (the Haunted Ship's Dazed count) no longer covers theirs, and just above the number of an intent that shows one of its own, so they don't cover an attack's damage (the Toadpole's Thorns it takes away on its attack); and an enemy whose next move takes over the intents already on screen gets that move's numbers (the Seapunk's block).
- The audits no longer report the Dazed an Entomancer's Personal Hive gives you as unexplained, a Play Preview after you pick a card to transform or exhaust that the preview kept in your hand (BEGONE! on an Infection), or an enemy stunned by its own Imbalanced as a move the forecast missed; nor, after a play that wins the fight, Osty's HP (Bone Shards), the Hex and afflictions its caster's death takes off, or the cost of a card the game stops modifying as the fight ends (Spiked Gauntlets), or your orbs' values then (Focus), or a card the game logs as made but never adds (Collision Course's Debris); a card that summons more than once (Dirge) isn't reported for its extra summons; and a relic that has no tag by design (Biiig Hug) firing isn't reported as a missing tag.
- Playing Simpleton (or Stampede) counts the card it auto-plays at the end of this turn: the Play Preview and the card's tabs showed the turn without it.
- An enemy your Thorns kills during its own attack still reacts to that attack's hit (a Bowlbug Rock's Imbalanced when your block takes it whole), as the game does; and no longer reported by the forecast audit.
- Ashwater, Purity and Gambler's Brew, where you choose how many cards to exhaust or discard, show `?` when you have cards they could take: they were predicted to take every card they could (Ashwater's Feel No Pain block for your whole hand).
- The play audits no longer report a kill your own pick caused (True Grit+ exhausting Howl from Beyond, which hits every enemy as your turn ends).
- Frames no longer slow down while a long search runs on a board that has stopped changing (with Simpleton and a big draw pile, every frame read the board and every card again).
- The settings check no longer logs a warning about Darkstone Periapt (or any relic whose reminders were read before the game's cards were known) as the game loads.

### Spire QoL 2.0.0
Spire QoL now works out what cards, powers, relics, enemies and potions do by reading the game's own code, instead of hand-written copies of their rules. Predictions follow the game exactly, keep up with game updates on their own, and show `?` wherever something isn't followed yet, never a certainty the game doesn't keep.

#### Added
- Play Preview: hold a card where letting go would play it, point at a potion's Drink or aim one, and Incoming Damage, the Death Skull and the enemies' intents show the turn as it would go after it.
- Intent Forecast: later turns show what each attack will really hit for (Strength an enemy gains, Weak wearing off, Vulnerable on you), sleeping enemies show the attack that follows their last sleeping turn, and creatures an enemy summons make their own moves.
- New tags: the bonuses paid as your turn ends (Orichalcum, Screaming Flagon, Hailstorm, Cloak Clasp), Iteration; a Relic Counters row for each Bomb.
- Run Reminders is four features, each with its own switch; Ethereal Fade has its own switch.

#### Changed
- When ending your turn gives you another turn first, Incoming Damage shows "+1 turn" instead of a damage number.
- The reminders between fights (events, card rewards, shops, the map) are read from the game's code too: each option's and relic's icons follow what it really does.
- New names for the features and a settings menu grouped by where each thing shows. Your settings, layouts and widget places are kept.
- Game v0.114.0 support. Faster loading and less garbage in busy fights.

#### Removed
- Biiig Hug's tag (its Soot never makes a shuffle worth avoiding) and the Free Card tag (v0.114.0 took Tune's free-card power out).

### Main Saves 1.0.27
#### Changed
- Shared code: the card you're holding can be read (Spire QoL's Play Preview).
- Shared code: the frame loop's timing makes no garbage of its own, and counts dev mode's checks apart; the hand, the local player in a run and nodes' keys read without making anything; node names made once. No change in Main Saves.

### Spire QoL 1.27.1
#### Fixed
- Minions die with the last enemy that isn't one, as in the game: killing the Ovicopter takes its Hatchlings with it, so the lethal tab and Incoming Damage count them gone (their attacks were still predicted).
- An enemy's move that applies two of its numbers multiplied shows their product: Axebot's Boot Up gives Strength for each Axebot that came before it (it showed 2 where it applied 8).
- The map legend no longer keeps a relic's icon after the relic changes (Sword of Stone becoming Sword of Jade left its count beside Elite), nor an event option a stale icon row.
- An event option no longer shows a relic's icon with 0% when it can't give a card the relic cares about (Strike Dummy on Bugslayer's Exterminate).
- The checks no longer report Gremlin Horn (or another tab that a kill sets off) firing at a target its tab didn't aim at.
- Centennial Puzzle's draws count when a play loses you HP some other way than its own cost (an enemy's Galvanic on a Galvanized card, Thorns hitting back, a Corrupted card): the Shuffle Warning shows the shuffle they cause, and the checks expect them.
- Red Skull's Strength counts from the moment a play's HP loss takes you to its threshold, so the rest of the play hits harder: Hemokinesis' own HP cost, then its attack (it predicted the hit without the Strength).
- The checks no longer report No Draw stopping a play's draws (none were predicted), nor cards a play would have made when the fight ended before it made them (Stomp killing the last enemy with Personal Hive's Dazed still to come).
- Leading Strike's Shivs count as two (the checks expected one, and the cards in your hand after it one short).
- A teammate's arrows in an enemy (the Fool's Impaled) are read as theirs, not yours.
- The board's quick check sees a power's own state change (Skittish's block this turn), so the turn forecast and the tabs work it out again instead of keeping last frame's.
- Crab Rage's Strength and 99 block count when its ally dies whatever its own move is (a Buff intent too): the forecast had neither.
- The checks no longer expect Imbalanced or Parrying Shield to fire during the play that sets them up: they act in the enemy turn and as your turn ends.
- A crossed tab whose effect a play makes before a part the simulation can't follow shows its count, not a chance: Personal Hive's Dazed on Neow's Fury (whose pick from your discard pile isn't followed) showed 0%?.
- The checks no longer report a summoner's new minion's powers as its move's (the Fabricator's bots get Minion as it makes them), nor Decisions, Decisions' draws, Black Hole and Pale Blue Dot around your pick (counted as unchecked: the pick is simulated apart from them).
- The mod makes far less garbage while nothing changes in a fight (it made most of the game's), so the memory clean-ups that pause the game for a few milliseconds come much less often. Also the Shuffle Warning with an unplayable card in hand, the card tabs (an Ethereal card's fade most of all), Relic Counters, Intent Forecast, Potion Tabs, the checks, the card tabs in shops and Rest Site Preview at the fire.

#### Changed
- A card whose draws No Draw (Battle Trance) would stop gets No Draw's tab, plain (its icon already shows the crossed card).
- The slow-frame log line for the game's long frames gives the mod's share in its frame and in the game's hooks, instead of calling the rest the game's own work.

### Main Saves 1.0.26
#### Changed
- Shared code: a replaced on-screen row is taken out at once, so the one replacing it isn't renamed (a stale row left behind). No change in Main Saves.
- Shared code: Godot's names made once, the local player kept for the fight, the mod's code in the game's hooks timed. No change in Main Saves.

### Spire QoL 1.27.0
#### Added
- A crossed tab that only some outcomes set off shows its chance in the corner (a random hit that might wake a sleeping enemy, or land on a Thorns enemy); without a number it's certain. Under Show chances.
- Incoming Damage: hover the sum for every way the enemy turn can go for you, the most likely first, each with its chance and what's different (`Lose 11 HP (+2)`, `Burn +2`, `I Am Invincible block +10`), in a box no wider than what it lists.
- Setting **Incoming Damage: most likely outcome** (under Show chances, on by default).
- Incoming Damage stays up while you pick one of a few cards mid-fight (a discovery, a potion's choice), so you can weigh what to take against the enemy turn.
- Personal Hive's crossed tab shows how many Dazed the play puts into your draw pile: every hit makes its amount, so it grows through the fight and with multi-hit attacks.

#### Changed
- Writes far less to the game's log, which the game and every other mod share: the checks' lines, timings and summaries stay inside the mod (error reports still carry them), and a warning appears once per launch.
- Incoming Damage shows the most likely outcome, its chance before the number, when a roll decides how the enemy turn goes (a draw at the end of your turn, I Am Invincible somewhere in your draw pile, a random target); it used to show the worst. The skull still shows whenever you might die, with its chance, and the Fairy in a Bottle or Lizard Tail line whenever one might save you, with its chance.

#### Fixed
- On the game's main branch: card predictions, Incoming Damage, potion tabs, the rest preview, free-card tabs and the event reminders' card reading named game parts only the beta branch has (Explosive, Simpleton, Free Card, Bath Robes, the potion slots' list, the Dread ascension, a late damage multiplier, the extra turn's source), which stops the code holding them on main. Each is used only where the game has it now, and main goes without what it doesn't have.
- A replayed card (Echo Form, Burst) has the numbers its earlier plays gave it, read from the card's code: Rampage, The Ball, Claw and Maul hit harder on the replay, a Goopy card blocks 1 more, a Momentum card hits harder by its amount, and a Vigorous card's replay loses its bonus (the enchantment turns itself off after the first play). Thrash's replay is `?` for now.
- FTL draws only on the plays that start with fewer than its limit of plays finished this turn: a replay that makes the third doesn't draw.
- Incoming Damage no longer flickers between the chance and the number every frame.
- The block check counts a Frost orb the play channels and then pushes out (Chill into full slots), from the simulator's own evokes.
- Chaos, The Magician and Trash to Treasure: their random orb is predicted (Lightning, Frost, Dark, Plasma or Glass, each 1 in 5) instead of doing nothing, so Incoming Damage, the lethal tab and the other tabs count what it does at the end of your turn. An orb another mod adds shows `?` where it acts.
- Cards that take cards into your hand from your draw or discard pile (Wish, Secret Weapon, Secret Technique, Seeker Strike, Locked In, Anointed, Ki Chant, Hologram, Dredge, The World, All For One, Graveblast, Arrow Stab, Summon Forth): the card taken leaves its pile in the prediction, so a later draw or shuffle can't bring it back, and it acts in your hand (a Burn taken burns you at the end of your turn).
- Havoc, Cascade, The Devil and Lost Lute: the cards they play from the top of your draw pile are predicted (each card it could be, by its share of the pile; the known top card when you put it there), with what each does, where it was nothing before. Havoc's card is exhausted, the others go to your discard pile, and The Devil+ plays them upgraded.
- Reboot: its draws come from your hand, draw pile and discard pile shuffled together, as in the game; they came from the draw pile as it was.
- Personal Hive's Dazed and Biiig Hug's Soot go into your draw pile at a random spot in the prediction, so a later draw in the same play or at the end of your turn can draw them.
- Gremlin Merc: the Sneaky and Fat Gremlins its death calls join the prediction at once (with every HP each can roll), so a later hit of the same play, an attack on every enemy, or a random target (Lightning, Juggernaut) can land on them.
- Unceasing Top: its draw when your last card resolves is part of the prediction (the card it draws, and what reacts to the draw), at the moment the game makes it, also for cards played by Stampede at the end of your turn.
- Blossom Shot: the Stretch it gives (the damage it dealt) is part of the prediction, for block later in the turn (I Am Invincible at its end).
- Co-op: with Count teammates' hands on, a teammate's Stampede and Simpleton plays at the end of their turn are predicted from their hand; a teammate's Sic 'Em is no longer read as yours.
- A card that stops for your choice (Survivor's discard, Burning Pact's exhaust, Wish's pick) is predicted with the pick that changes nothing (a plain card), and its tabs follow your actual pick once you've made it: no more `?` on Burning Pact while a Drum of Battle is in hand, or on Wish with a Burn in your draw pile. A Cleanse also takes its card out of your draw pile in the prediction.
- Steam's main branch v0.111.1 (the same game as v0.111.0) is checked: one download runs on both branches, and on main the mod no longer reports at launch that its coverage wasn't checked against the game.
- On Steam's main branch, the rules main's game does differently from beta's are predicted main's way: Buffer stops Brightest Flame's HP loss, Omnislice's splash is unpowered (Envenom and the like don't react; Thorns still does), Juggling's copy comes as the third Attack is played, and Ceremonial Beast's Plow always gives its Strength.
- Card tabs settle sooner after the board changes: each card's simulation starts alongside the turn forecast's instead of after it.
- The checks hold The Boot's tab to the target you played at (it shows with the aim marker when only some targets have a hit it raises), and accept a move's power that lands with no applier (Slimed Berserker's Weak).
- The Boot has a tab: on an attack with a hit that gets past block for less than its minimum (6 into 5 block loses the enemy 5, not 1), with the aim marker when only some targets have one. The checks hold it to The Boot's flash; other relics and powers that only change a number still need no tab.
- Your hand after a play counts only the cards it makes into your hand: Undeath's copy (and The Sun's card) go to your discard pile, and only one of Severance's three goes to your hand.
- Knockout Blow's stars count only when its attack kills (Black Hole's damage from them too); they were counted on every play.
- Relics and powers whose effect only showed as a tab now happen in every prediction: Corrosive Wave's poison for each card drawn, Arsenal's and Fertilizer's Strength for cards made, Helical Dart's Dexterity for a Shiv, Whittling Knife's Aim on a shuffle, Rainbow Ring's Strength and Dexterity, Compost's energy when an enemy dies, Demon Tongue's heal, and Hand Drill's Vulnerable when you break an enemy's block (the rest of the attack hits harder).
- Mini Regent's Strength counts on the card that spends the stars (it lands before the card hits), in every prediction.
- Omnislice hits every other enemy for its target's damage, as Rain Shot does: its damage and lethal tabs count them.
- A Corrupted card hurts you for 2 after it plays, which sets off what reacts to losing HP (Centennial Puzzle's draw); an Inky card's Weak is counted too.
- Incoming Damage never counts block you might not get: I Am Invincible somewhere in your draw pile (not known to be on top) is a chance, and when the outcome is the same either way the panel shows the block without it. The forecast check accepts either.
- Two Orbits (or Automations, Cacophonies, Panaches) each count on their own, as in the game: the energy tab shows what playing the card gives back, from each copy that gets there, and a count starts over once it does.

### Spire QoL 1.26.0
#### Added
- Quick setup, the settings menu's first page, which it opens on at your first launch: a switch for each part of the mod with the game's art beside it (damage you'll take, enemies that die, enemy intents, enemies' next moves, counter relics, potion tabs, reminders on card rewards, events, shops and the map, rest sites, chances), card tabs as four levels shown on real cards (none, minimal, moderate, full) with amounts and the target marker, and Everything for every default at once.

#### Changed
- The tabs of powers that act on every card you play, whatever the card, start off: Afterimage, Gravity, Serpent Form, Monologue, The Sealed Throne, Tender, Strangle, Oblivion and Slow (their tab sat on every card). Turn each on in the settings menu. A tab that's on every card until it's used up, like Vigor, stays on.
- Settings menu: the game's art beside each feature's switch (a heart for Incoming Damage, the skull, the intent icons, the card reward, the map button...) and beside the options it fits (the target arrow, a crossed Thorns tab, the magnifier, a tab's number or chance).

#### Fixed
- Your hand after a play counts the cards the play moves into it or out of it: Hologram, Wish, Secret Weapon, Secret Technique, Seeker Strike, Locked In, Arrow Stab, Graveblast, Dredge, The World, Anointed, All for One, Summon Forth and Ki Chant take cards into it (Neow's Fury, where you choose how many, is `?`); Glimmer, Photon Cut and Thinking Ahead put cards back on your draw pile; Reboot takes your whole hand.
- Cards a relic or power puts into your hand join it in every prediction: a card Feral sends back, Withering Presence's Wither, Calamity's and Juggling's cards, Burning Sticks' and Music Box's copies (Music Box's is Ethereal). A full hand sends them to your discard pile.
- An enemy's poison at the start of its turn is damage like any other: Shriek stuns at its threshold (a Terror Eel poisoned below it skips its attack), Slippery, Hard to Kill and Intangible cap it, and a sleeping enemy wakes.
- Withering Presence's tab no longer stays on every card after its count starts over.
- The event check no longer reports what a relic an option gave you did as you got it (Cursed Pearl's gold from This or That).
- Pact's End deals no damage, in every prediction, unless your exhaust pile holds enough cards (when it glows gold).
- The checks no longer report your death when Fairy in a Bottle or Lizard Tail saves you: a death is the game's own, not your HP reaching 0 on the way to the heal.


### Main Saves 1.0.25
#### Changed
- Shared code: writes less to the game's log (a warning appears once per launch). No change in the game.
- Shared code: a widget can stay up over a card choice mid-fight (Spire QoL's Incoming Damage). No change in Main Saves.
- Shared code: parts of the game only Steam's beta branch has are used only where the game has them, so one download runs on both branches. No change in Main Saves.

### Main Saves 1.0.24
#### Changed
- Shared code: tidied to the analyzers every build now runs (ordinal string comparisons, no unused code). No change in the game.
### Spire QoL 1.25.0
#### Added
- Draw and energy tabs show how many: the cards the play makes Dark Embrace, Vicious, Motif, Game Piece, Iron Club, Joss Paper or Centennial Puzzle draw (only those that fit in your hand), and the energy Subroutine, Yah!, Orbit, Automation, Ivory Tile or Nunchaku gives. Motif stacked draws its amount for each melody the card is the first to play this turn.

#### Fixed
- Inspect: a reward that rolls its rarity first no longer lists Ancient cards it can never give (Lost Lute at Infested Automaton's Study), and says so with each rarity's chance, so a rare's small chance isn't a surprise.
- Inspect: a marked card's ring goes around the card itself (it left a gap above and was hidden below), and the cards you didn't mark are darkened instead of see-through.
- The turn forecast is no longer reused from just before a play began, for a frame, when the game changed the board mid-frame; the Fool's arrows count as a board change.
- Predictions no longer treat two possible outcomes as one when they differ only in your energy, Focus, orb slots, Glass orbs or the turn's card counts (one of them could be shown for both).
- The check of the state after a play no longer reports a mismatch for a play the simulator marked as not modelled (it showed `?`): it counts it as unchecked, with the reason.
- The checks hold the lethal tab of the play that wins a fight to who it killed (it wasn't checked, nor counted as unchecked). The checks that couldn't run on a play now say so in the combat summary: the lethal tab with no board captured after the play or no death chances, your powers and given-up bonuses with no state after the play, and what a card draws when its chances weren't worked out.
- Regen heals you at the end of your turn before the enemies act, so a hit it lets you survive no longer shows the skull. Drawing a Void during a play takes its energy (its chance, when the draw is random).
- Your hand after a card that discards or exhausts other cards (Survivor, Cinder, Burning Pact, Fiend Fire...) is that much smaller in every prediction: draws after it have the room it left (Calculated Gamble in a full hand draws them all), and Cloak Clasp, Regret and the like count what's left. A card that discards or exhausts your whole hand takes its Burns and Ethereal cards with it. A card that may discard a Sly card from your hand isn't held to a certainty it can't keep (the Sly card plays itself, not predicted yet): a kill chance on it shows its `?`. The checks compare your hand's size after each play.
- Drum of Battle's energy when another card exhausts it from your hand: certain when the card takes your whole hand (Fiend Fire, Stoke, Second Wind), its exact chance when one card at random (Cinder, True Grit), and unknown when you choose the card (Brand, Burning Pact, Cleanse...). Its own exhaust under Corruption gives its energy too.
- Something the mod reads from the game that a game update renamed or changed no longer gives a confident prediction from a guessed value: predictions built from it show their `?`, with the reason naming what couldn't be read, and a member of the wrong type is reported like a missing one.
- A card aimed at an enemy, when no enemy can be hit, is no longer predicted to put its debuffs and poison on you.
- Dev mode says in the log that error reports are kept on this machine (it said they went to Sentry).
- Error reports keep the actions of the cards Stampede or Simpleton could auto-play (they were left empty), so the report replays as the game ran.
- Stampede and Simpleton picking one of several identical copies of a card is one possible outcome, not one per copy.
- A card drawn this turn that Stampede, Simpleton or Hellraiser plays counts as played from your hand: with a full hand, its own draws are no longer one short, and the hand isn't one card smaller afterwards. A card of yours being played no longer takes a slot in a teammate's hand when they draw.

### Main Saves 1.0.23
#### Changed
- Shared code: a game member found but not of the type asked for is reported like a missing one, and reads can be watched for what they couldn't give. No change in the game.
- Shared code: the mod frame loop says when it is running, so code called from the game mid-frame can tell; the frame loop, feature loading and game lookups are tidied. No change in the game.

### Spire QoL 1.24.6
#### Fixed
- Pocketwatch: a crossed tab on the card that takes this turn past its limit of cards, giving up next turn's extra draws (like Art of War and Pael's Tears).
- Necrobinder: a summon tab on cards whose Osty hit damages an enemy with your Sic 'Em (it was missing).
- Gremlin Horn: its energy and its draw when an enemy dies count in the predictions (the tab was right; the energy after the play wasn't).
- The end-of-turn check no longer counts Necro Mastery's hits during the enemy's turn as your end of turn's (logs and error reports only).
- Ethereal cards: the playable glow rings the card instead of showing through its see-through frame.
- Much less memory used each frame in fights: the predictions are worked out again only when something on the board changed, so fewer pauses to clean up memory.
- The play check no longer reports a play that ends your turn (Void Form) for what the end of the turn changed (Chains of Binding clearing Bound); that play's state after is counted as not checked (logs and error reports only).

### Main Saves 1.0.22
#### Changed
- Shared code: the memory each part of the mod's per-frame work allocates is measured. No change in the game.

### Spire QoL 1.24.5
#### Fixed
- The coverage check no longer reports game v0.113.0 (the first beta build, whose coverage was already reviewed) as a version it wasn't checked against (logs and error reports only).

### Spire QoL 1.24.4
#### Fixed
- Multiplayer: the play check no longer reports Legion of Bone's summon on each teammate, or the Die For You a newly summoned Osty gets, as unexplained (logs and error reports only).

### Spire QoL 1.24.3
#### Fixed
- Exploration Progress shows the run timer's clock from the top bar (it could show another picture, and on the main menu's Guide page a power's icon).
#### Changed
- Guide: the Exploration Progress entry says more plainly what it means.

### Spire QoL 1.24.2
#### Changed
- Slow-frame logs and the timing stats name each part of the work that runs after the features (the settings menu, drawing card tabs, saving settings, the dev dashboard) instead of grouping them as "late frame".

### Main Saves 1.0.21
#### Changed
- Shared code: work run after the features each frame is timed under its own name. No change in the game.

### Spire QoL 1.24.1
#### Changed
- The draw chance tab on Pillage and Scrape shows the most likely number centred above its chance, with room between them, instead of in the corner.

### Spire QoL 1.24.0
#### Added
- **Tabs on cards**: one switch for every tab on cards, with the kinds of tab and each tab under it.
#### Changed
- Settings: every option sits directly under the switch it depends on (each feature's options under its own switch; Run Reminders' places and Inspect under Run Reminders).
- Book of Five Rings' heal marker is Regen's green plus instead of the heart, so it stands out on the red relic.
- Guide: the Exploration Progress entry describes what it shows today.
#### Fixed
- The settings menu's Guide page no longer stutters every couple of seconds: its example cards stop redrawing once they've settled.

### Spire QoL 1.23.0
#### Added
- Settings by category. **Show chances** turns every chance the mod shows on or off at once (off: only what's certain), with a switch for each under it: death chances, the draw chance tab, Intent Forecast's random moves (new) and the chance under event icons.
- **Kinds of tab** on the Card tabs page: plain tabs, crossed tabs (warnings) and the aim marker, each its own switch, so you can keep warnings only.
- **Reminders by place** on the Outside fights page: Run Reminders on card rewards, at events, in shops and on the map, each one switch for every relic.
#### Changed
- Each option sits indented under the feature it changes, and is greyed out (saying what it needs) while that feature is off. Death chance moved under Show chances.
- Guide: the Ethereal example is Ascender's Bane held over a Strike, the two fanned like a hand, so you can see the card behind it through it.

### Spire QoL 1.22.1
#### Fixed
- Pillage's draw chance could be wrong with Iteration (75% shown where the chance was 25%).
- Pillage's predictions no longer slow down or end in `?` when your draw pile holds Attacks of several kinds.
- Hellraiser: a Strike you draw now plays itself in the predictions (at a random enemy), instead of making them uncertain.

### Spire QoL 1.22.0
#### Added
- Draw chance tab: Escape Plan shows the chance it draws a Skill (and gains its block); Pillage shows the most likely number of Attacks it draws, and Scrape the most likely number of cards it draws that cost 0, each with its chance. Worked out from your draw pile's contents, never its order. Its own switch in Card tabs, on by default.

### Spire QoL 1.21.12
#### Fixed
- Escape Plan's block counts only when the card it draws is a Skill, with each outcome's chance (it was counted as certain); Pillage keeps drawing while it draws Attacks; Scrape's discards leave your hand, so a Burn it discards no longer counts at the end of your turn.

### Spire QoL 1.21.11
#### Fixed
- Pael's Tears no longer warns on a card that gives its energy back: energy a card gains when played (Production, Turbo, Sunder on a kill, Double Energy, Epic Retrieval's arrows and the rest) now counts toward what you have left.
- The crossed tabs for giving up a relic's bonus (Art of War, Ripple Basin, Pael's Eye, Pael's Tears, and Biiig Hug's) are now checked against what the game did, and so is your energy after each play.

### Spire QoL 1.21.10
#### Fixed
- The checks behind every prediction count each part they leave out, with the reason, instead of excusing it unseen: the effects of random auto-plays, a random kill or a draw the simulation couldn't account for, and a shuffle whose draws depend on the target. The intent, potion, reminder and rest checks are counted too.

### Spire QoL 1.21.9
#### Changed
- About page: the philosophy adds "What's shown is what happens": the exact outcome or chance, or a ? where something isn't modelled.

### Spire QoL 1.21.8
#### Fixed
- Incoming Damage's end-of-turn block now lists an orb evoked at the end of your turn (Consuming Shadow evoking Frost: its block was counted but not listed), and the forecast check no longer reports that block as missing.
- The play check no longer reports a Waterfall Giant that was already about to blow as killed by a play that didn't touch it.
#### Changed
- Silver Crucible no longer marks treasure rooms on the map: whichever treasure room you enter first has no chest, so no route avoids it.
- Proc Indicators works out each card's tabs only when something changed, instead of on every frame.

### Main Saves 1.0.20
#### Changed
- Shared code: any part of a feature's per-frame work can be timed on its own. No change in the game.

### Spire QoL 1.21.7
#### Fixed
- Ethereal cards fade as one picture: a copy of the card is drawn once at full opacity and that picture is faded, so the art no longer shows through the frame. It's drawn again only when the card changes, and a card it can't copy fades layer by layer as before.

### Main Saves 1.0.19
#### Changed
- Shared code: a part of the mod's per-frame work can be timed on its own. No change in the game.

### Spire QoL 1.21.6
#### Fixed
- Ascender's Bane's art no longer draws white while it's faded (1.21.3 and 1.21.4).
#### Changed
- Ethereal cards fade layer by layer again, as before 1.21.3: the whole-card fade is taken out, since it never drew the card quite as the game does.

### Spire QoL 1.21.5
#### Fixed
- An Ethereal card that can't be drawn inside the whole-card fade (Ascender's Bane drew washed out since 1.21.3) fades layer by layer instead, as before. The mod logs which card and why.

### Spire QoL 1.21.4
#### Fixed
- Evil Eye gains its block twice once you've exhausted a card this turn, and Death's Door again for each Repeat once you've applied Doom this turn; both were predicted as one gain (the block, and what reacts to each gain: Juggernaut's damage).
- The end-of-turn check reported Devoted Sculptor's Forbidden Incantation as not applying the Ritual its intent showed (the game applies it with no applier).

### Spire QoL 1.21.3
#### Fixed
- Fetch's hit wasn't predicted (Osty's damage, the enemy's HP after it, Bone Flute's block): cards that make Osty attack are now read from the game's own tag instead of a list that missed it.
- Intent Details showed Toadpole's Spike Spit giving 2 Thorns; it takes 2 away (shown as -2).
- Ethereal cards fade as a whole: the card art no longer shows through the frame and text drawn over it (in your hand and on the event inspect screen).
#### Changed
- The update note on the main menu says it's checking while GitHub hasn't answered yet.

### Spire QoL 1.21.2
#### Fixed
- Intent Details showed every power a move could apply when only one branch of it runs (Entomancer's Pheromone Spit showed both +1 and +2 Strength). It now shows the branch that will run, decided from what you can see (its Personal Hive, a power it has, a free slot, how many times it has respawned), and a ? where that can't be known yet (Intent Forecast's later moves).
- Pael's Tears warned on a card that spends your last energy even when the play gives energy back (Orbit, Automation, Subroutine, Yah, Ivory Tile, Nunchaku). It now warns only when the card leaves you with no energy once the play has resolved, which is what the relic checks at the end of your turn.

### Spire QoL 1.21.1
#### Changed
- Developer mode only (never on in a released download): the game writes files for a development dashboard and keeps its own error reports there instead of sending them. No change for players.
- Session summaries: the play that wins a fight no longer makes its turn count as unchecked (the state after it can never be checked: the fight is already over); the skip is still counted.
#### Fixed
- A card's tabs could stay on the previous board's for a frame after its simulations were already done, and the check of the tabs shown was skipped as "simulation still exploring" on simulations that took a fraction of a millisecond.
- The session's counts kept on disk (sent on the next launch if the game crashes) could fail to save as a fight started.
- The same timing slip could make the check of a play report a missing tab and its block (Falling Star with Child of the Stars) when it compared against a prediction that wasn't ready yet. A check against a prediction that really isn't ready now skips every tab the simulator gives, and counts the skip, as it already did for a calculation that stopped at its cap.

### Main Saves 1.0.18
#### Changed
- Shared code: log lines and frame timings can be listened to, and error reports can be kept locally instead of sent. No change in the game.

### Spire QoL 1.21.0
#### Added
- Session summary (settings, General; on): with Send error reports on, one summary of counts is also sent per play session: how many turns the predictions were checked and matched, how often a calculation was too big, how long they took. Nothing personal and no game state; it shows how rare the reported problems are. Turn it off on its own with its switch.

### Main Saves 1.0.17
#### Changed
- Shared code: the overlay reports each frame's timing to listeners. No change in the game.

### Spire QoL 1.20.13
#### Changed
- Busy boards are worked out completely: random hits (Lightning, Juggernaut, random-target cards) that land the same way in a different order now count as one outcome, so a fight like four Defects with full Lightning orbs finishes in about a second instead of never, with exact chances. In multiplayer, outcomes that differ only in a teammate are no longer mixed up.
- Incoming Damage, Teammate Incoming Damage and the Death Skull carry a ? while they wait more than a moment for a newer result. In the rare fight too big to work out, Incoming Damage shows ? instead of a number (nothing promised either way), and an enemy's death chance starts from the kills already certain.

### Spire QoL 1.20.12
#### Changed
- Code cleanup: the build has no warnings left (redundant null checks removed). No change in the game.

### Spire QoL 1.20.11
#### Changed
- Code cleanup: unused imports and an unused forecast property removed. No change in the game.

### Main Saves 1.0.16
#### Changed
- Shared code: unused imports removed. No change in the game.

### Spire QoL 1.20.10
#### Changed
- No more blinking: while a prediction catches up with the board (on each hit of a busy play), a card keeps the tabs it showed, and Incoming Damage and the Death Skull keep their last numbers, until the new result is in. Each card updates as soon as its own result arrives.
- When a prediction hits one of its search limits, it's now sent with the error reports, so how often that happens in real fights can be seen.

### Spire QoL 1.20.9
#### Changed
- Smoother frames on busy boards: the mod now waits at most 8 ms a frame for its predictions (it could wait up to a quarter of a second, and the Incoming Damage forecast had no limit). Anything not ready by then appears a moment later, as results come in from the background, which now update every quarter second.
- The log's combat summary says how long predictions kept the game waiting, and how often an exploration hit one of its limits.

### Spire QoL 1.20.8
#### Changed
- The card-play check now also compares the tabs a card showed in your hand with what the mod predicts as its play begins, when nothing happened in between, so a tab left showing from an older board is caught.

### Spire QoL 1.20.7
#### Fixed
- In co-op, a game over could take every floating panel (Incoming Damage, Relic Counters, Intent Forecast, Rest Preview...) down with the fight's screen, leaving them broken until a restart. The panels now step out of the game's fight screen as it closes.

### Main Saves 1.0.15
#### Fixed
- Shared code: panels survive the game freeing the screen they were drawn under.

### Spire QoL 1.20.6
#### Changed
- The buff and debuff icons in an enemy intent's corner (Intent Details, Intent Forecast) are half their earlier size, so they read as part of the intent.

### Spire QoL 1.20.5
#### Fixed
- Sending an error report could freeze the game for several seconds on some PCs (once, when a prediction check found a mismatch). Reports are now sent from a background thread, without capturing the game's call stack.

### Main Saves 1.0.14
#### Fixed
- Rebuilt with the shared error reporting fix (reports never stall the game).

### Spire QoL 1.20.4
#### Fixed
- A freeze of a second or more caused by the mod's own work is reported the first time it happens, not only from the second.

### Main Saves 1.0.13
#### Fixed
- Rebuilt with the shared slow-frame reporting update.

### Spire QoL 1.20.3
#### Fixed
- The lethal tab check counts a Waterfall Giant the play brought to 0 (about to blow) as dead, as it is.
- In multiplayer, the enemy-turn check no longer reports enemy HP when a teammate's Stampede or Simpleton played a card at the end of the turn (that pick isn't predicted); the turn is counted as not checked.

### Spire QoL 1.20.2
#### Changed
- Rest Preview sits on the outer side of your character at the fire: to the right of a character sitting on the right (in multiplayer), as it sits left of one on the left.
- Intent Details and Intent Forecast: a move's buffs and debuffs (Strength 1, Weak 2) are small icons in the corner of the buff or debuff intent they belong to, like the block number on a defend, instead of a row beside the intents that read like another attack.
#### Fixed
- The play check no longer reports Free Attack (and the other free-card powers) as not firing when the card gives the charge back (Unrelenting).
- The fight's audit summary names every skipped check properly (a teammate's action during your choice, auto-played cards).

### Spire QoL 1.20.1
#### Fixed
- A card that gives you a power you don't have yet (Child of the Stars) lost all its tabs: its simulation failed reading that power.
- The play check no longer reports Slow as not firing when a card stacks it: Slow only flashes when it raises a hit.

### Spire QoL 1.20.0
#### Added
- Intent Details: on each enemy's intent during your turn, the block its move gains (a number on its defend intent) and each buff or debuff it applies, with its icon and amount (Strength 3, Weak 2). On by default (In fights).

### Spire QoL 1.19.5
#### Changed
- Mods that say they don't change the game but do can be listed in the project's reporting settings, so their effects aren't reported as Spire QoL's mismatches.

### Main Saves 1.0.12
#### Fixed
- Rebuilt with the shared error reporting update.

### Spire QoL 1.19.4
#### Fixed
- A few of the mod's reactions to the game's own events (combat history changes, relic and power flashes, choosing an event option, Mend) could let an error reach the game's code; they now catch it.
- With a mod that changes the game loaded, a crash in Spire QoL's own code is reported again (mismatches still aren't); a crash with that mod's code in it isn't.

### Main Saves 1.0.11
#### Fixed
- Rebuilt with the shared error reporting update.

### Spire QoL 1.19.3
#### Fixed
- On the beta branch's v0.113.0 build (before the v0.113.1 hotfix added EnchantmentModel.GainsBlock), no card's tabs were simulated: the mod named that member, which the v0.113.0 game doesn't have. Proc tabs and lethal tabs work there again.
- A Corpse Slug killed by your Thorns during its attack now stuns the other one (Ravenous) before it moves, in Incoming Damage and the Death Skull; any enemy killed during the enemy turn sets off its death effects before the next one moves.
- Block gained while cards are auto-played at the end of your turn (Daughter of the Wind on a Stampede attack) shows in Incoming Damage's block.
- Piercing Wail (and other cards that take enemies' Strength this turn) against an enemy with Artifact: Artifact takes it, so the enemy's intent stays as it was.
- The audits no longer report a card's missing simulator tabs when its simulation couldn't be built (that's reported once, as a crash); a missing game member is one report, not one per card.

### Main Saves 1.0.10
#### Fixed
- Rebuilt with the shared error reporting update (a missing game member is one report).

### Spire QoL 1.19.2
#### Fixed
- The audits now check the lethal tab against the board each play leaves, report tabs of powers (and crossed tabs) that every outcome predicted but that didn't fire, and total the death chances shown against what happened, reporting a large drift.
- A proc set off by a random hit or a drawn card is only excused when the simulator predicted it in some outcome; otherwise it's reported.

### Spire QoL 1.19.1
#### Fixed
- Teammate predictions use the same simulation as yours: their Fairy in a Bottle and Lizard Tail now keep them alive in the forecast, and a hit that kills them counts in full, as yours does.
- Teammate Incoming Damage shows HP loss no block stops (Regret, Beckon, Bad Luck) on its own line, as yours does.
- The card play check no longer reports a mismatch that comes from a teammate's hand while Count teammates' hands is off.
- The Guide no longer lists Demise among the HP loss that can hit you (only enemies get it, from Powdered Demise).

### Spire QoL 1.19.0
#### Added
- Incoming Damage shows HP loss no block stops (Regret, Beckon, Bad Luck, Demise) on its own line with a heart, under what gets through your block, instead of adding it to the incoming damage: it no longer looks like block you're short of.

### Spire QoL 1.18.5
#### Fixed
- The audits no longer report a mismatch when the outcome that happened was one the simulator hadn't explored yet, or a branch it doesn't model: those checks are skipped and counted in the fight's summary.

### Spire QoL 1.18.4
#### Changed
- Where part of an outcome isn't simulated yet (Hellraiser playing a drawn Strike, an end-of-turn auto-play from a hand that changed), chances show as a range with a ? instead of an exact number.
- The fight's audit summary counts every check it skipped and every outcome it couldn't simulate, by reason.

### Spire QoL 1.18.3
#### Fixed
- Predictions: a card made into a full hand goes to your discard pile, so your hand size never counts past 10 (Cloak Clasp, Screaming Flagon, Obsidian Vice).

### Spire QoL 1.18.2
#### Fixed
- Predictions remember cards placed on top of your draw pile (Headbutt, Thinking Ahead, Recall, Glimmer, Ki Chant...) and draw them first; a shuffle forgets them, and Perfect Fit's card is on top after one.
- I Am Invincible: counted as a chance when copies of it are somewhere in your draw pile (it was only counted when every card there was one), and for certain when it's known to be on top.

### Spire QoL 1.18.1
#### Fixed
- Predictions count what you'd draw. A card that draws (and Stampede picking one) draws from your draw pile as it is: a Burn or Regret you might draw acts at the end of your turn, an Ethereal card exhausts (Feel No Pain, Charon's Ashes), and Stampede can pick a drawn Attack, each with its chance. A full hand stops the draw, an empty pile shuffles your discard pile in, and Iteration and Pagestorm draw more, in the game's order.
#### Changed
- Exploration Progress: the clock is the run timer's, from the top bar.

### Spire QoL 1.18.0
#### Added
- Exploration Progress: a small clock and progress bar under the End Turn button while predictions are still working through every outcome (rare), so you know the ? marks will resolve.

### Spire QoL 1.17.0
#### Added
- Chances where a roll decides a death: your skull on Incoming Damage shows whenever an outcome might kill you, with the chance; lethal tabs carry the chance when the card makes a kill more likely without making it certain.
- A `?` beside Incoming Damage's result and the Death Skull's chance while not every outcome is explored, with chances as a range (40–55%) until they're exact.
#### Changed
- Death Skull: shows as soon as an explored outcome kills the enemy, with the range, instead of nothing until every outcome is known.

### Spire QoL 1.16.3
#### Changed
- Predictions explore every outcome. A fight with too many random outcomes used to stop at the first 128 and claim nothing past them (no certain kills, no lethal tabs); now the rest are explored in the background, and the tabs, Death Skull and Incoming Damage update when it's done. The first result shows as fast as before.

### Spire QoL 1.16.2
#### Fixed
- Hex (Spectral Knight): killing the enemy that cast it before your turn ends (with a card, or Stampede's end-of-turn pick) ends its Ethereal, so those cards stay in hand instead of exhausting. Predictions no longer count their exhaust (Charon's Ashes, Feel No Pain, Forgotten Soul) once the caster is dead.
- Forecast check: a turn with Stampede or Simpleton is checked against the branches that picked the same cards at the same targets. It was skipped whenever any possible pick drew a card, and is now skipped only when the pick that happened did.
- Forecast check: a turn that ends in your death is now checked (it was skipped, since no next turn came), so a death the forecast missed, or an enemy it showed dying that didn't, gets reported.
#### Changed
- Predictions: a card's target is kept in one place for every prediction, so the end-of-turn auto-plays (Stampede, Simpleton) and the card's own hits always agree on what it's aimed at. No change to what's shown.

### Spire QoL 1.16.1
#### Fixed
- Stampede: with more than one enemy, its end-of-turn Attack wasn't predicted at all (no Death Skull or chance, no damage); now each card it can pick and each enemy it can hit count.
- Stampede: a pick that draws a card (Pommel Strike) now counts its hit, so an enemy every pick kills shows certain death instead of a chance.

### Spire QoL 1.16.0
#### Changed
- Card rewards: Book of Five Rings' tab is on every offered card. On the pick that heals you, a heart sits in the tab's corner, and the tab is crossed when part of that heal would be wasted (you're missing less HP than it heals).

### Main Saves 1.0.9
#### Changed
- Rebuilt with the shared code update (no change in what it does).

### Spire QoL 1.15.4
#### Fixed
- The update notice and the About page's releases button open Spire QoL's own releases, not every mod's in the repo; when you're behind, the update notice opens the newest Spire QoL release.

### Spire QoL 1.15.3
#### Fixed
- Map: Membership Card and The Courier show beside Merchant in the legend (cheaper shops). The coverage check now counts a relic that changes shop prices or stock as one that changes shops; the eggs and Fresnel Lens, which change every card you get, stay off the map.

### Spire QoL 1.15.2
#### Fixed
- Events: the Inspect button beside options that give cards from a known pool (Colorful Philosophers, card rewards, transforms) was invisible: the game keeps its magnifier art as a plain image, which is now made into the button's icon. If that art is ever missing, it's reported.

### Spire QoL 1.15.1
#### Changed
- Shop: the relic icons beside a price sit further from the gold coin, each on a soft dark backdrop, and Lucky Fysh's net price is larger and centered under the price.
- Map: the relic icons beside the legend sit on the same soft dark backdrop, level with the legend's own icons.

### Spire QoL 1.15.0
#### Changed
- Card rewards: Bing Bong, Lucky Fysh and Book of Five Rings are tabs on the offered cards, like Strike Dummy's: Bing Bong and Lucky Fysh on every card, Book of Five Rings when taking one heals you.
#### Removed
- The card reward panel above the offered cards, and its Pael's Wing row (the relic's counter shows its sacrifices).

### Main Saves 1.0.8
#### Changed
- Rebuilt with the shared code update (no change in what it does).

### Spire QoL 1.14.11
#### Changed
- Error reporting: a build older than the oldest version reports are still taken from (read from the mod's GitHub repo at startup) no longer sends reports, since they would be about code that has been rewritten since.

### Spire QoL 1.14.10
#### Fixed
- With teammates: a teammate's Wuppy takes the attacks aimed at them, and a teammate's Howl from Beyond and I Am Invincible play at the end of the turn (their attack can kill an enemy before it acts), in Incoming Damage and the lethal tab.
- With teammates: against the Aeonglass, Withering Presence counts only your cards toward your next Wither (it has one per player).
- Howl from Beyond played from your exhaust pile no longer takes a card off your hand for Cloak Clasp's end-of-turn block.

### Spire QoL 1.14.9
#### Fixed
- Huddle Up no longer counts as drawing you cards, and Blade Symphony no longer counts as creating one: both act only on your teammates.
- With teammates: Huddle Up's draws and Blade Symphony's Shivs set off your teammates' own powers and relics (their Speedster, Arsenal, Pillar of Creation...), shown as their tabs on your card; Constellation's draws do the same for the teammate you aim it at. Glimpse Beyond's Souls count as created by you, once per Soul for each teammate.

### Spire QoL 1.14.8
#### Fixed
- A power a card gives you gets its tab on that card when it fires on the same play: Pale Blue Dot played as your 5th card this turn draws next turn at once.
- The proc audit no longer reports an enemy's debuffs coming off when the play killed it and it stayed in the fight (the Waterfall Giant's eruption).

### Spire QoL 1.14.7
#### Changed
- Intent Forecast: a random pick shows its moves side by side on one row, each with its chance above it, so every row is one turn and a roll stands apart from the turns its rules make certain (those stay lined up with the intent on screen).

### Spire QoL 1.14.6
#### Fixed
- Intent Forecast's intents line up with the intent on screen: the power icons and chances beside them no longer push them off centre.

### Spire QoL 1.14.5
#### Changed
- The Guide covers every feature: Teammate Incoming Damage, teammates' tabs on your cards and the Update Notice are explained there too.

### Spire QoL 1.14.4
#### Changed
- Intent Forecast drops its turn numbers: the row just above the intent is next turn, and each row up is a turn later.

### Spire QoL 1.14.3
#### Fixed
- Intent Forecast: no backdrop at all, and the turn numbers, chances and power icons sit level with their intents.

### Main Saves 1.0.7
#### Changed
- Rebuilt with the shared code update (no change in what it does).

### Spire QoL 1.14.2
#### Changed
- Intent Forecast has no backdrop, and its turn numbers, chances and power icons bob with the intents.

### Spire QoL 1.14.1
#### Fixed
- Intent Forecast's intents bob in step with the enemy's intent on screen instead of each on its own.

### Spire QoL 1.14.0
#### Added
- Intent Forecast shows what each buff or debuff move applies: the power's icon and amount beside its intent (Corpse Slug's Goop: Frail 2), read from the move itself.

### Spire QoL 1.13.1
#### Changed
- Intent Forecast shows while you hover an enemy's intent (not the enemy), stacked upward right above it: `+1` just over the intent, later turns higher (beside it when there's no room above).

### Main Saves 1.0.6
#### Changed
- Rebuilt with the shared code update (no change in what it does).

### Spire QoL 1.13.0
#### Added
- Teammates' powers and relics get tabs on your cards: when a card you play sets off something of a teammate's (Rally's block setting off their Juggernaut, for example), it shows with that source's icon, like your own, plain or crossed by the same rule. A source you both have shares one tab, the amounts added. Their effects already counted toward lethal and Incoming Damage; now you can see them.
#### Fixed
- A teammate's power or relic firing no longer lights up your tab for the same power or relic.

### Spire QoL 1.12.3
#### Fixed
- Intent Forecast showed nothing when hovering an enemy: its panel failed while drawing the intents (each game intent icon is now set up once it's on screen).

### Spire QoL 1.12.2
#### Fixed
- Rally's block goes to every living teammate in the predictions too, not just you, worked out on each (their Dexterity and Frail): it counts toward their Incoming Damage and sets off what reacts to their block (a teammate's Juggernaut can kill an enemy, which changes your lethal tab).

### Spire QoL 1.12.1
#### Fixed
- Pen Nib: while the attack it doubles was being played, every other attack in hand was predicted to deal double too, which could show a lethal tab on a card that doesn't kill. Only the attack it's bound to is doubled.
- Impatience and Fetch were still counted as drawing when they don't (an Attack in hand; Osty dead or Fetch already played this turn): the earlier fixes for them never took effect.
- Block on play follows the game's own rule for each card: Sovereign Blade gains block only while you have Parry, and Pillar of Creation and Shroud gain none when played.
- Make It So's return tab counts the cards the play puts in your hand (Bundle of Joy): when they fill it, Make It So goes to your discard pile instead, and the tab is gone.

### Spire QoL 1.12.0
#### Added
- Intent Forecast: hover an enemy to see its next moves after the intent on screen. Every turn its rules make certain is shown, then each move a random pick can make, with its chance. It's worked out from the enemy's move rules and the moves it has made this fight, never from a roll.

### Spire QoL 1.11.8
#### Changed
- About page: the philosophy now says what the mod will show about enemies' next moves (the move when the enemy's rules decide it, the odds when a roll does) and where it shows chances.

### Spire QoL 1.11.7
#### Fixed
- Outbreak's poison damage during the play is predicted: every enemy's poison ticks right away, as many times as Accelerant allows.
- Accelerant's extra poison ticks count every player's Accelerant, also on an enemy that had no poison yet, and playing Accelerant raises the ticks in the same prediction.

### Spire QoL 1.11.6
#### Fixed
- Tabs and the lethal skull follow a card upgraded in your hand (Blessing of the Forge, Armaments): its simulation was kept from before the upgrade.
- Echoing Slash hits every enemy again for each enemy it kills.
- Expose takes its target's block (and Artifact) in predictions.
- An enemy's poison death at the start of the enemies' turn stuns a Ravenous Corpse Slug before it attacks, so Incoming Damage no longer counts its hit.
- The Endless Conveyor's dishes show relic icons for what the dish does (Fried Eel adds a card).
- Event option icons and the mod's checks no longer sometimes miss what the game's code does: reading it on two threads at once (the coverage check runs while the game loads) could fail silently.

### Spire QoL 1.11.5
#### Fixed
- Impatience no longer counts its draws when you have an Attack in hand, so a full-hand prediction no longer hides the Make It So return tab on it.
- Fetch counts its draw only on its first play each turn, and only while Osty is alive.
- Fisticuffs' block includes Dexterity and Frail.
- Fasten adding block to a Defend is no longer reported as a missing tab.

### Spire QoL 1.11.4
#### Added
- About page in the settings menu: the version and author, links to the project on GitHub, its releases and its issues, the mod's philosophy, and every release's patch notes with their dates (paged; search finds a line in any release). It's read from the changelog and the README built into the mod.

### Spire QoL 1.11.3
#### Changed
- Card reward panel (Bing Bong, Book of Five Rings, Lucky Fysh, Pael's Wing): now centered above the offered cards, under the "Choose a card" banner, its relics side by side and a little bigger; left of the cards when there's no room above. It used to sit at the screen's left edge, easy to miss. A panel you moved stays where you put it.

### Spire QoL 1.11.2
#### Fixed
- Shop reminders: relic icons beside a price (Book of Five Rings, Bing Bong, Lucky Fysh...) now sit left of the game's coin instead of covering it.

### Spire QoL 1.11.1
#### Fixed
- Draw counts after Ki Chant (Motif's draws, the Shuffle Warning): its shuffle when your draw pile is short no longer counts your hand as shuffled in (only Reboot does that), the card it puts into your hand takes hand room, and the cards it looks at leave the draw pile before anything draws.
- Byrdpip's count of Byrd Swoop plays no longer reported as an untracked relic: it only matters at rest sites, and its counter shows it.

### Spire QoL 1.11.0
#### Added
- Map reminders: on the map, left of each row of the legend, your relics and quest cards that make that kind of room unusually good or bad: Black Star and Sling of Courage by Elite, Eternal Feather and Girya by Rest, Planisphere and Dowsing Rod's quest card by Unknown, Meal Ticket by Merchant, Maw Bank crossed by Merchant until you buy something, and more. Heals on entering and counts show under the icon. Hover one for its tooltip and to light up those rooms on the map. Each has a switch in the new Map column.
#### Changed
- Settings menu regrouped: **In fights** (its features, with each one's options under its name), its detail pages (Card tabs, Relics, powers, Cards), **Outside fights** (Run Reminders and Rest Preview, the event options, and every reminder with its Card rewards, Events, Shops and Map switches), **General** (update notice, checks, error reports) and the Guide. "Only what I have" now also works outside fights (your relics and deck).
- Guide page: the map reminders.

### Spire QoL 1.10.0
#### Added
- Inspect: a magnifier (the game's inspect cursor) right of an event option that gives cards at random from a known pool. It opens a screen with every card the option can give, grouped as it draws them (Colorful Philosophers: its commons, uncommons and rares; Glass Eye: its five rewards; a transform's pool). Click the cards you'd be happy with to see the chance each reward offers one, and across the rewards. Your relics that apply to a card show their tab on it, with a button to mark all their cards. For a transform of a card you choose (Astrolabe, event transforms), pick the card you'd transform from your deck to see exactly what it can become; transforms you don't choose (Pandora's Box) draw from your whole pool and get no Inspect. Marks are kept for the run. Setting: **Inspect event cards** (General page).
- Guide page: the Inspect button.

### Spire QoL 1.9.0
#### Added
- Settings: **Chance under event icons** (General page) turns the number under card relics' event icons off.
- Checks: after an event option or a card reward pick, each new card is compared with the egg and Fresnel Lens rules (reported when a rule said the relic changes a card that arrived unchanged), and each chance under an event icon is logged with whether one of its cards came up.
#### Changed
- Settings: the tabs on offered cards (Strike Dummy, Miniature Cannon, Mystic Lighter, Vitruvian Minion) moved to the Relics page's Outside fights section, with a switch each for card rewards, events and shops, like the other reminders. Settings from 1.8.0 for them start on again.
#### Fixed
- The event check now knows exactly which icons an option showed: a card relic reacting where its icon was left out (no card it changes could come up) is reported.

### Spire QoL 1.8.0
#### Added
- Tabs on cards you're offered outside fights (card rewards, an event's choice of cards, the shop): Strike Dummy and Fake Strike Dummy on Strikes and cards that make one (Begone!), Miniature Cannon on upgraded Attacks, Mystic Lighter on enchanted Attacks, Vitruvian Minion on Minion cards and cards that make one. Each has its own switch (Relics page).
- Guide page: an offered card with these tabs.

### Spire QoL 1.7.1
#### Changed
- Run Reminders: a reward's cards are worked out by the game's own code, your relics and the run's modifiers included (Dingy Rug's colorless cards, Prismatic Gem's other characters' cards), so the chance under an icon counts them.
- Run Reminders: a random transform's chance is one number; a range shows only when your deck has cards that transform from a different pool (colorless or curse).
#### Fixed
- Run Reminders: Mystic Lighter beside an option that enchants your cards only when an Attack of yours can take that enchantment (Tezcatara's soup: your Strikes), and Miniature Cannon beside an upgrade only when an Attack of yours can be upgraded.
- Run Reminders: the eggs no longer show beside an option that upgrades the cards it gives (Astrolabe); Miniature Cannon does.
- Run Reminders: Glass Eye's rewards are read rarity by rarity (2 commons, 2 uncommons, a rare), for the right chance.

### Spire QoL 1.7.0
#### Added
- Run Reminders: under an egg's or Fresnel Lens' icon beside an event option, the chance that a card it changes is among the cards you're offered (or, for a random transform, that the new card is one), worked out from the option's own pool, filter, rarity odds and card count.
- Run Reminders: Strike Dummy, Miniature Cannon, Mystic Lighter and Vitruvian Minion beside event options. Strike Dummy and Vitruvian Minion where a Strike or a Minion card can come up (Begone! counts: it makes a Minion Strike); Miniature Cannon where a card is upgraded, or an egg would upgrade an Attack you get; Mystic Lighter where a card is enchanted (Tezcatara's Nutritious Soup, enchant picks), or Fresnel Lens would enchant an Attack you get. Each with its chance, as above.
- Guide page: an event option with a chance under its icon.

### Spire QoL 1.6.3
#### Fixed
- Run Reminders: an ancient's Sea Glass option is read as cards from Sea Glass's character's pool, not yours, so the eggs and Fresnel Lens show by that pool's cards. A reward filter that can't be worked out before you choose (Glass Eye's per-rarity rewards) counts every card of its pool, so no icon is left out.

### Spire QoL 1.6.2
#### Fixed
- Run Reminders: Fresnel Lens and the eggs show beside an event option only when a card they change can come from it, read from the option's own code (its reward's pool and filter, its fixed cards, a transform's pool). A curse no longer gets Fresnel Lens, and "choose a Power" no longer gets Molten Egg.

### Spire QoL 1.6.1
#### Fixed
- Guide page: the red slash sits across Sozu's icon in the shop example, and the Retain and Sly example card shows both keywords in its text, as it would in your hand.
- Run Reminders: a crossed relic icon keeps its slash centred even where its row is taller than the icon.

### Spire QoL 1.6.0
#### Changed
- Rest Preview is now a sum beside your character, like Incoming Damage: your HP, the rest heal, a line for each relic that changes it (Regal Pillow, Stone Humidifier, Night Terrors) or heals you when the boss fight starts (Pantograph, Bath Robes), and the HP you'll have, with what's wasted in orange.
- Guide page: the example cards come from every character, and the free-card examples show the game's green 0 cost.
#### Added
- Rest Preview in multiplayer: hover a teammate while Mend is on offer to see what Mend would leave them with.
- Guide page: Rest Preview sums, and Run Reminders' card reward rows, shop prices and event icons.
#### Fixed
- Rest Preview no longer shows a second rest while the first heal plays out.

### Spire QoL 1.5.1
#### Changed
- The aim marker on tabs is a third larger, growing up and to the left over the tab icon's corner, so it's easier to see.

### Spire QoL 1.5.0
#### Added
- Main menu: the game's settings gear to the right of the Spire QoL version note opens the Spire QoL settings menu.

### Spire QoL 1.4.0
#### Added
- Settings menu: a Guide page that shows how to read the mod, with example cards carrying every kind of tab, example Relic Counters rows and example Incoming Damage sums, drawn by the same code as in a fight.

### Spire QoL 1.3.0
#### Added
- Aim marker: a tab that happens only at some of the targets you could aim at (lethal, Mighty Wings, Curl Up, Asleep...) shows the head of the game's targeting arrow in its icon's corner.
- Synthesis: its free Power gets a free-card tab with the energy it saves, and a settings row.

#### Fixed
- Free-card tabs now show `?` when the cost is hidden (it was dropped before reaching the card).
- Free-card tabs no longer tell copies apart: the saving shows only when you saw that card's cost in your hand before the free card came, or no copy that looks the same has had its cost changed this combat (Frantic Escape).

#### Changed
- Settings wording: Indirect procs (the whole chain, not one step), Mighty Wings (at the right target), Envenom and Concoct (hits that get through block), Conqueror (anyone's, double damage).

### Spire QoL 1.2.4
#### Fixed
- Ki Hop played twice (Glam) no longer counts the second play's draws when its first hit knocks the target's last arrow loose; Wrest played twice draws only on its first play. Shuffle Warning and draw procs count the right draws.
- The play check no longer reports Stretch as unused after Cho Ki, which spends it and then gives the same Stretch back.

### Spire QoL 1.2.3
#### Fixed
- Kaiser Crab: killing one crab turns you to face the one left, as the game does, so Incoming Damage no longer counts its attack as a 50% stronger back attack.

### Spire QoL 1.2.2
#### Fixed
- Wuppy: a hit bigger than Wuppy's HP now carries its overflow on to your block and you, as the game does, so Incoming Damage no longer says 0 when that hit gets through; your Thorns now hits back on attacks Wuppy takes.
- The play check expected Ki Hop's and Wrest's draws even with a full hand; it now stops at 10 cards like the draw does.
- Constrict and Magic Bomb no longer count toward Incoming Damage once the enemy that applied them dies during your end of turn.
- Cards in hand and debuffs that hurt you at the end of your turn go through the game's damage math (Intangible makes each 1).

#### Changed
- Constrict, Magic Bomb, Demise, Disintegration and Insatiable Dominion act in the game's hook order with your other powers; cards in hand act in hand order.

### Spire QoL 1.2.1
#### Fixed
- Conductor's Baton: the play that completes three melodies now lowers the enemies' attacks in Incoming Damage (75% until your next turn).
- Cho Barbs' Thorns counted once, not twice, so Incoming Damage no longer doubles the damage it deals back to attackers; one Thorns tab instead of a second Cho Barbs tab.
- While an attack is under way, the other cards in hand no longer count the Vigor, Aim, Quietus or Gigantification it has already taken for itself.
- Run Reminders: Crystal Sphere's options show the icons for what its minigame can give (card rewards, a curse, gold, potions); options that add a curse card through the plain add-card command (Wuppy in Trouble's Injury, Museum of Torture) show the curse icons.
- Potion tabs check: Reptile Trinket and Belt Buckle are compared with the tabs the potion had, not with none.
- Checks: the enemy intent after a play is compared as the play leaves it (Weak, Tainted, Conductor's Baton); Show Off's flash on a kill and Strength that Possess Strength gives back on its owner's death are no longer reported; Steady Cadence's draws are known to the card scan.

### Spire QoL 1.2.0
#### Changed
- The end of your turn follows the game's order exactly: each player's effects in player order (a teammate before you acts first), Orichalcum checking your block before Pael's Eye exhausts your hand, then each player's orbs, Ethereal cards and cards in hand in turn.
- Ethereal cards exhausting at the end of your turn set off every exhaust effect, as during your turn: Dark Embrace's draws now count, and what those draws set off.
- Incoming Damage's breakdown names each end-of-turn source as the game does.
- A shot with no arrow does nothing (no attack), so a replayed shot that runs out of arrows deals only what its arrows allow.
- A teammate's arrows in an enemy you kill go back to them, with their Twine's block.

### Spire QoL 1.1.0
#### Changed
- The Fool's arrows are simulated: a shot spends an arrow before its attack and impales after it, every third powered hit of yours knocks an arrow loose, and a dying enemy drops them all. Yah and Twine come from the simulated play, so kills from procs count, and arrows that come back can be shot again in the same play.
- Orbs are channelled with your Focus at that moment, so a Focus change earlier in the play counts. Storm and Trash to Treasure channel through the same rules, and every channel counts toward Metronome.
- Necro Mastery fires whenever Osty loses HP: killing him, his attack hitting Thorns, and the hits he takes for you in the enemy turn.
- Bouncing Flask's poison: each bounce picks its own random enemy, and Snecko Skull adds to each.
- The Indirect procs setting judges each enemy's power on its own.
#### Fixed
- Bone Flute: block from Osty's attacks even when he isn't shielding you.

### Spire QoL 1.0.0
#### Changed
- The outcome simulator is rebuilt on the game's own rules: a card's play runs step by step, and every power, relic and enemy effect reacts through the same hooks the game uses, in the game's order. Each hit's damage and each block gain are worked out when they land, so anything that changes mid-play counts: Strength, Vigor, Vulnerable from the card itself, Pen Nib, Tender, Mighty Wings, Stretch.
- Proc tabs come from the simulated play: a tab shows when its power or relic fires in the simulation (plain: in every outcome for some aim; crossed: in any outcome). Procs set each other off as in the game: a draw from Dark Embrace sets off Speedster, The Sealed Throne's stars set off Black Hole, Kunai's Dexterity counts for the block after it.
- Damage numbers on proc tabs are the total the proc deals (every enemy it hits, each with its own modifiers), not the damage per enemy before modifiers.
#### Added
- Unsettling Lamp's doubled debuffs count in every prediction.
- A check that the simulator's damage for each card's first hit matches the game's own number (reported when it doesn't).
#### Fixed
- Cho Ki keeps your Stretch (it gives back what it spends).

### Spire QoL 0.46.4
#### Fixed
- Pen Nib on a card that plays more than once: only the play that brings its count to 10 is doubled, not every play. At a count of 8, the replay's second play is the doubled one.
- Mighty Wings: the Strength from a hit of 30 or more now counts for the same attack's later hits, so Repeat Shot and other multi-hit attacks deal what the game deals.
- The event check no longer reports the HP the game sets to 0 when a run ends (the last Proceed after a win).

### Spire QoL 0.46.3
#### Changed
- Free-card tabs show ? on Frantic Escape. Each play raises that copy's cost for the rest of the combat, and under a free card every copy shows 0, so you can't tell what this one would save. The rule covers any card whose cost changed for the rest of the combat (Snecko Eye's re-roll too).

### Spire QoL 0.46.2
#### Changed
- Rest Preview is one panel at the right edge of the screen instead of lines under the options, which covered the option names and the game's descriptions. Before the boss with Pantograph or Bath Robes it shows Boss fight HP: Rest 30 → 53 → 77/77 (with what the two heals waste past your max) against Don't rest 30 → 55/77. It's a movable widget.
- The settings check now runs as a test before every release instead of reporting from players' games. In game it only logs.

### Spire QoL 0.46.1
#### Fixed
- Tender: a card that plays more than once hits for 1 less (and blocks 1 less) on each later play, since Tender takes 1 Strength and Dexterity after every play. Kills, lethal and Incoming Damage now count that.
- The settings check no longer reports the HP-loss relic tabs (Tungsten Rod, Self-Forming Clay, Emotion Chip, Centennial Puzzle, Demon Tongue, Red Skull) as rows without a rule, or Make It So's tracker row as a row without a tracker.

### Spire QoL 0.46.0
#### Added
- Free-card tabs: with Tune's free card (or Unrelenting's free Attack, Pounce's free Skill), each card in your hand that would use it up shows the energy it saves. It shows ? when Snecko Eye has re-rolled the card's cost, because the free card shows that cost as 0. 0-cost and X-cost cards get a crossed tab, since they use the free card up for nothing.
- Rest Preview: at rest sites, the HP resting leaves you with and how much of the heal is wasted. At the last rest site before the boss, with Pantograph or an unused Bath Robes, the HP the boss fight will start with, under every option, and how much of the rest heal doesn't carry into the fight.

### Spire QoL 0.45.0
#### Changed
- HP-loss tabs show only when the play really sets the relic off. Your block, Tungsten Rod, Beating Remnant and Buffer now count, and so does enemy Thorns hitting you back past your block. Tungsten Rod's tab needs some HP loss to get past your block. Self-Forming Clay, Emotion Chip, Centennial Puzzle, Demon Tongue, Rupture and Inferno need HP actually lost (a 1-HP cost with Tungsten Rod sets none of them off). Red Skull needs the real loss to reach its threshold. The crossed Thorns tab still shows on every attack that can hit a Thorns enemy.
#### Fixed
- Incoming Damage and the other predictions count a card's own HP cost: Buffer it uses up is gone for the enemy turn, Beating Remnant's budget shrinks, and Inferno fires only when HP is really lost.

### Spire QoL 0.44.0
#### Added
- Tungsten Rod: a tab on cards that cost you HP (it takes 1 off), like Self-Forming Clay and Emotion Chip. It now also has a row in the settings menu's In fights section.

### Spire QoL 0.43.1
#### Fixed
- Tiny card icons (Make It So, Right Hand Hand, Whistling Arrows in the tracker, on tabs and in the settings menu) are centred on the card's art; they sat a little high.

### Spire QoL 0.43.0
#### Changed
- Settings: the Relics page has two sections. In fights keeps the On cards and Tracker columns. Outside fights lists the Run Reminders relics with a column per place they show (Card rewards, Events, Shops), each with its own switch and All on / All off. A note says when Run Reminders is off on the General page. Relics you switched off before stay off everywhere.
#### Fixed
- Settings: Run Reminders switches no longer show up under Other on the Card tabs page.

### Spire QoL 0.42.3
#### Fixed
- Repeat Shot at X 0 shoots no arrow, so it no longer gets the Whistling Arrows return tab, a kill or arrow-dislodge count from the shot, or Covering Fire's teammate block. Every arrow rule now asks the same question: does this play really shoot?

### Spire QoL 0.42.2
#### Fixed
- Settings: Potion Tabs has its own on/off switch on the Features page, like every other feature.

### Spire QoL 0.42.1
#### Fixed
- Multiplayer: the coverage check no longer reports Self Deprecate. What it does for teammates (Joy cards into their hands, created by you) doesn't change the turn's outcome; your Sadness and created-card procs were already counted.

### Spire QoL 0.42.0
#### Added
- Relic tracker: Make It So's count (your Skills this turn toward its next return), shown with the game's tiny card while it's in your fight, including a copy from an Attack Potion; it flashes when your next Skill brings it back.
- Return tabs: the play that brings a card back to your hand gets a tab with that card as its icon (Make It So on the Skill that completes the count; Right Hand Hand on cards costing 2 or more, and Whistling Arrows on shots, while they're in your discard pile). None when your hand would be full.
- Settings: a Cards page for these cards (their tabs and the tracker row).
#### Fixed
- Make It So, Right Hand Hand and Whistling Arrows coming back count in your hand size after a play only when your hand has room (a full hand sends them to the discard pile).

### Spire QoL 0.41.0
#### Added
- Potion tabs: in fights, a tab hanging under each potion (point down) with the relic that drinking it sets off: Reptile Trinket on every potion, Belt Buckle on your last one, and White Beast Statue on every potion while your slots are full (its potion reward would be lost).

### Spire QoL 0.40.0
#### Added
- Run Reminders in shops: the icons of relics that buying an item sets off, left of its price (Bing Bong, Book of Five Rings and Lucky Fysh on cards, with the price after Lucky Fysh's gold in green under it; Sozu and Belt Buckle crossed on potions; Maw Bank crossed on everything while it still gives gold).
- Incoming Damage: when ending your turn now gives you another turn first (Pael's Eye, Extra Turn), its icon and "+1 turn" above the sum, which is still the enemies' next turn.
- Relic tracker: Pael's Flesh as a turn timer (1 more energy from turn 3), off by default like the others.

### Spire QoL 0.39.0
#### Added
- Tabs: Fertilizer and All Is Well (its block) on cards that create a Sadness; Whittling Knife on cards whose draws shuffle; Mighty Wings on attacks with a hit of 30 or more in every branch (block it takes counts, overkill doesn't); Compost (yours or a teammate's) on attacks that kill in every branch.
- Monarch's Gaze on random-target attacks: each enemy's attack drops by the hits it takes, branch by branch.
- Multiplayer: Covering Fire's block for your teammates on each of your shots counts in their Incoming Damage (no tab: it's theirs).
#### Fixed
- Cards that transform cards (Begone, Charge, Seance, Compact, Primal Force, Punch of Joy) count those as created cards for Regalite, Pillar of Creation, Arsenal and other created-card tabs: the game treats a transformed card as created.
- Pael's Tears isn't crossed on a card whose Sown enchantment gives back the energy it spends.
- A Skill that brings Make It So back to your hand counts it there for end-of-turn effects (Cloak Clasp, Screaming Flagon, Regret).

### Spire QoL 0.38.0
#### Added
- End-of-turn auto-plays count in Incoming Damage, the Death Skull and card tabs: Stampede and Simpleton (a random card from your hand: every card they could pick, and every target, is explored), Howl from Beyond in your exhaust pile, and I Am Invincible when it's certainly on top of your draw pile (every card there is a copy).
- Explosive enemies: the damage their death deals every player counts in Incoming Damage and the Death Skull, and attacks that kill one get a crossed tab. Axebots with stock left get a crossed tab too (a new one takes its place and attacks).
- Lunar Pastry with Black Hole: Black Hole's end-of-turn damage to every enemy counts (lethal, Death Skull).
- Pael's Eye: ending a turn without playing a card exhausts your hand first, so Feel No Pain, Charon's Ashes and Forgotten Soul go off for every card and Burn or Regret in your hand don't.
- Insatiable Dominion (Dread): its end-of-turn damage to you is in Incoming Damage.
#### Changed
- Error reports: the end-of-turn check now checks turns with auto-plays it predicts (it skipped every turn with one); Queen, Kin Priest and enemies that revive are reviewed as not changing what's predicted.

### Spire QoL 0.37.4
#### Fixed
- Multiplayer: Intercept's predictions move the attacks on the teammate it covers onto you (they take nothing from attacks, yours are multiplied by the players you cover + 1). Before, playing it was predicted with the hits as they were, so its tabs understated the damage coming to you.

### Spire QoL 0.37.3
#### Added
- Multiplayer: a tab on your Power cards when a teammate's Imitation Learning is aimed at you (they'll play a copy).
#### Fixed
- Multiplayer: cards aimed at a teammate (Lift, Constellation, Demonic Shield, Ignition) are predicted once per teammate, with their block or orb going to that teammate. Before, the simulator applied them to you: a Lift on a teammate lowered your own Incoming Damage in that card's predictions, and Ignition's Plasma went into your orbs. Mimic's block comes from the targeted teammate's block, and Constellation's draws are theirs, not yours.

### Spire QoL 0.37.2
#### Fixed
- Ice Lance hits once: its 3 is the Frost it channels, not hits. Its damage, kills and lethal were counted three times, which also hid the Thunder tab when it evokes a Lightning (Thunder only hits an enemy the card doesn't kill).
- Error reports: a shuffle predicted by a card whose hit ends the fight (Compile Driver on the last enemy) isn't reported when the draws never come; the card check flags an attack with a Repeat value and no hit count in its code.

### Main Saves 1.0.5
#### Changed
- Rebuilt with the shared code update (no change in what it does).

### Spire QoL 0.37.1
#### Fixed
- Thunder counted once: a card that evokes Lightning (Dualcast, Zap or Ball Lightning into full slots) no longer gets an extra Thunder hit on a random enemy in its predictions (lethal, kills, the stun and wake tabs).
- Multiplayer: while the game waits for every player to finish ending the turn, your end-of-turn effects have already run; Incoming Damage, the Death Skull and the forecast check no longer use a forecast made then, which counted your orb passives and end-of-turn block a second time.
- Error reports: Run Reminders reads the cards Blitz's Neow option gives; the play check no longer reports plays aimed at a teammate that the simulator still applies to you (Ignition), and no longer looks for the Waterfall Giant's about-to-blow state on other enemies; Energy Surge's card check is reviewed (energy for every player).

### Spire QoL 0.37.0
#### Added
- Setting **Count teammates' hands** (multiplayer, off by default): predictions also use the cards in teammates' hands, which you only know if they tell you: Ethereal cards exhausting at end of turn (Feel No Pain block, Charon's Ashes and Forgotten Soul damage), Burn, Decay and Regret.
#### Fixed
- Multiplayer: a teammate's Ethereal cards exhausting at end of turn are simulated (their Feel No Pain block, and Charon's Ashes or Forgotten Soul damage, which can kill an enemy before it acts). The enemy-turn check counts them; what's shown leaves them out unless the new setting is on, since you can't see their hand.

### Spire QoL 0.36.2
#### Changed
- Game v0.113.1: Stretch now boosts an Adroit card's block even when the card gains no block itself (an Adroit attack), and the card spends it. The Stretch tab, the predictions and the Pael's Legion and Vambrace tabs follow.
#### Fixed
- A replayed Adroit card's later plays are predicted without the Stretch, Pael's Legion or Vambrace bonus its first play used up.

### Spire QoL 0.36.1
#### Added
- Error reports check Run Reminders: what an event option did against what its icons said (cards, curses, gold, HP loss, potions, and relics that should have reacted), and the card reward panel against your pick (cards added, Lucky Fysh's gold, Book of Five Rings's heal).
#### Fixed
- Lucky Fysh's gold on the card reward panel counts every gold modifier the game applies, not only relics.

### Spire QoL 0.36.0
#### Added
- Run Reminders: on the card reward screen, a panel with your relics that react to the card you take and their counters (Bing Bong, Book of Five Rings, Lucky Fysh, Pael's Wing). On events, the icons of your relics that change what an option does, beside it: Tungsten Rod on HP loss, Bing Bong, Book of Five Rings, Lucky Fysh and the eggs on cards (Bing Bong crossed on curses), Darkstone Periapt on curses, Bowler Hat and Dragon Fruit on gold (Ectoplasm crossed), Sozu and Belt Buckle crossed on potions, the rest-site relics on options that rest. Each has a switch in the settings menu.
- docs/RELICS.md: every relic in the game and what the mod shows for it, in fights and outside them.

### Spire QoL 0.35.8
#### Added
- A Necro Mastery tab on cards that kill Osty (Bone Shards, Sacrifice): Osty's HP times its amount, to every enemy, through block.
#### Fixed
- Osty's attacks (Bone Shards, Poke, Sweeping Gaze, Flatten, High Five, Rattle, Snap, Sic 'Em, Right Hand Hand, Squeeze, Unleash, Protector) count in the predictions, with Osty's own damage: lethal, kills, Incoming Damage, and the tabs that depend on them (Slippery, Curl Up, Crab Rage...). Enemy Thorns hits Osty, not you.
- A replayed attack on a Slow enemy hits harder on its later plays (Slow counts each play).
- Error reports no longer flag the Waterfall Giant's 999999999 HP once it's about to blow, or a relic that acts after a fight-ending hit (logs and error reports only).

### Spire QoL 0.35.7
#### Fixed
- The Yah tab shows when the card's procs (Violent Chord after a Wah) finish off an enemy holding your arrows: its death knocks them loose.

### Spire QoL 0.35.6
#### Fixed
- Capture Spirit's damage counts in the predictions: it can kill (lethal), and it gets the crossed Slippery tab when it would spend a Slippery charge.

### Spire QoL 0.35.5
#### Fixed
- Swift's draw comes after the card's own effects, so cards that card puts in your hand (Vitriol's Sadness) take room first: from a full hand it draws nothing (Shuffle Warning, draw procs).

### Spire QoL 0.35.4
#### Fixed
- Pael's Legion and Vambrace tabs show on cards whose Adroit enchantment gains block, attacks included: its block is doubled and uses them up.

### Spire QoL 0.35.3
#### Fixed
- Adroit's block on a card that isn't a block card (an attack) no longer counts your Stretch, which only boosts block cards (block after the play, Incoming Damage).

### Spire QoL 0.35.2
#### Fixed
- Pael's Legion and Vambrace tabs also stay off cards without a block number when nothing would land: Fisticuffs under No Block, Entrench with no block.

### Spire QoL 0.35.1
#### Fixed
- Timber's hit on every enemy after its kill counts in the predictions (lethal, kills, Incoming Damage).
- Pael's Legion and Vambrace tabs no longer show on block cards under No Block (nothing to double), and a replayed block card's later plays get normal block in the predictions.
- Error reports no longer flag Burst or Duplication being used up by the card they replay, cost changes from Brilliant Scarf (and other cost effects that aren't on the card), or discarded cards shuffled back into the draw pile (logs and error reports only).

### Spire QoL 0.35.0
#### Added
- Vigor and Gigantification tabs on the attacks that will spend them (Akabeko's Vigor on turn 1, for example).

### Spire QoL 0.34.2
#### Added
- The mod's own slow frames (over 50 ms) are sent as error reports, grouped by which part of the mod took the time. Slow frames that aren't the mod's (a slower PC, loading) are only logged; every slow frame of the mod's is logged.
#### Fixed
- Error reports no longer count Violent Chord's damage short when Slippery (Vantom) took it down to 1 (logs and error reports only).
- Block and damage from cards Lost Lute plays at random are no longer reported as unpredicted (logs and error reports only).
- A played card's random cost going back to normal is no longer reported as an untracked cost change (logs and error reports only).
- Punch of Joy turning a Sadness into Joy counts as its own created card (logs and error reports only).

### Main Saves 1.0.4
#### Changed
- Rebuilt with the shared code update (no change in what it does).

### Spire QoL 0.34.1
#### Added
- A slow-frame line in the game log: when the mod's work in one frame takes over 30 ms, which part took the time; when a frame stalls with the mod's share small, that it was the game's own work (logs only).

### Main Saves 1.0.3
#### Changed
- Rebuilt with the shared code update (no change in what it does).

### Spire QoL 0.34.0
#### Added
- A Nostalgia tab on the Attacks and Skills it will put on top of your draw pile.
#### Fixed
- Judgement kills its target at or below its threshold in the predictions (lethal, Incoming Damage, the enemy turn).
- A replayed attack's later plays hit without the Vigor (and Gigantification) its first play used: Wah Touch played twice with 8 Vigor hits 12, then 6.
- Unsettling Lamp: its tab shows on cards whose debuff is temporary (Dark Shackles), and the Strength loss and poison it doubles count in the predictions.
- The Hermit's discard makes room before it draws, so a full hand draws as many as the game does; a Curse it exhausts counts as an exhaust.
- The Magician's new orb slots come before its channels, so it no longer predicts evoking your orbs.

### Spire QoL 0.33.2
#### Fixed
- The play check no longer reports Throwing Axe firing on the first card of each fight: its double-play tab comes from the game's own play count (logs and error reports only).

### Spire QoL 0.33.1
#### Fixed
- Double-play tabs (Throwing Axe, Echo Form...) and the replay tab no longer show on cards that can't be played, such as curses.

### Spire QoL 0.33.0
#### Added
- A Stretch tab (the Fool) on block cards that will spend your Stretch. Cho Ki keeps it (it puts back what it had), and Entrench's block doesn't use it.

### Spire QoL 0.32.0
#### Added
- Incoming Damage shows a skull beside what you'll lose when the enemy turn kills you.
- When Fairy in a Bottle or Lizard Tail would keep you alive, Incoming Damage adds a row with its icon and your HP after the enemy turn (the Fairy is used first, as the game does; each heals you from 0).

### Spire QoL 0.31.40
#### Fixed
- Motif's draws (your first Wah, Cho and Ki each turn) count for the Shuffle Warning and draw procs, so a melody card that draws past your draw pile is marked.
- Ki Chant played several times shuffles when a later play finds your draw pile short; that shuffle counts for shuffle procs.
- A replayed shot at an enemy that isn't Impaled hits harder on its later plays with Serrated Arrows (its first play impales it): Rapid Shot played 4 times now counts 2, then 3 a hit (lethal tab, kills, Incoming Damage).
- The forecast check counts the full hit when an enemy's attack kills you and Fairy in a Bottle brings you back (logs and error reports only).

### Spire QoL 0.31.39
#### Fixed
- Repeat Shot hits once per energy (X): with no energy it deals nothing, so it no longer shows lethal (its Nunchaku, Kunai and Shuriken tabs still count it as an attack played).
- Slumbering Beetle: each hit through its block takes a Slumber stack, and the last wakes it stunned, so the prediction after the play and the forecast know it won't act.
- Adroit (enchantment): its block on every play of the card counts (block after the play, Incoming Damage, Juggernaut).
- The play check: Blossom Shot's Stretch, and Slumber counting down on a hit, are no longer reported (logs and error reports only).

### Spire QoL 0.31.38
#### Changed
- The Death Skull sits a little further from the HP numbers.
#### Fixed
- Swift's draws count (the Shuffle Warning, draw procs) the first time its card is played.
- Orbs you channel that get pushed out by later channels in the same play count their evoke (Voltaic filling your slots with Lightning).
- The play check: a Plasma orb evoked by a channel gives energy; an enemy power your end of turn sets off anyway (a Lightning orb waking the Lagavulin Matriarch or stunning a Shriek enemy) firing on a play with no tab is expected (logs and error reports only).

### Spire QoL 0.31.37
#### Added
- Mismatch and coverage reports are tagged with the card played, the check, the relic or power involved and the encounter, so related reports can be found together.
#### Fixed
- Surrounded (Kaiser Crab): a card aimed at the crab behind you turns you to face it, so after the play the other crab's attack is the one 50% stronger (intents and Incoming Damage after the play).
- Cho Ki keeps your Stretch for every play of a replay (it puts back the Stretch it uses).
- The Moon counts the Shivs it creates, The Magician the orbs it channels and the slots it adds, and Wheel of Fortune's draws count your hand after it's discarded; Ki Chant's discards count on every play of a replay.
- The play check: Sown's energy, Wrest's draws at an enemy it un-Impales, a new Axebot coming in with Stock, and procs set off by The Fool's random plays are no longer reported (logs and error reports only).
- The forecast check skips a turn followed by an extra turn instead of the enemy turn (logs and error reports only).
- A tab could show greyed out (its text and backdrop dimmed, like a disabled enchantment) when the card it hangs on had shown a disabled enchantment; tabs now always show at full color.

### Spire QoL 0.31.36
#### Fixed
- A replayed attack that makes its target Vulnerable (Break played twice) now counts the extra damage of its later plays in the lethal tab, kills and Incoming Damage.
- The play check no longer reports Razor Tooth as not firing: it never flashes, so the check now looks at whether the played card was upgraded (logs and error reports only).

### Spire QoL 0.31.35
#### Added
- Inferno: cards that cost you HP get a tab for its damage to every enemy, and its damage from losing HP at the end of your turn (Regret, Burn, Decay) or during a play (Galvanic, enemy Thorns) counts in Incoming Damage, kills before enemies act and the lethal tab.
#### Changed
- Error reports aren't sent while another mod that changes the game is loaded (its manifest says it affects gameplay, or it adds cards, relics, powers or monsters); the log says so once. Every report lists the other mods loaded.
#### Fixed
- The forecast check skips a turn where Stampede auto-played an attack at the end of your turn (a random card at a random target) (logs and error reports only).
- The play check: One-Two Punch being used up by the attack it replays, and Plow taking the Ceremonial Beast's Strength when it stuns her, are no longer reported (logs and error reports only).

### Main Saves 1.0.2
#### Changed
- Rebuilt with the shared code update (no change in what it does).

### Main Saves 1.0.1
#### Changed
- Rebuilt with the shared code update (no change in what it does).

### Spire QoL 0.31.34
#### Fixed
- The forecast check no longer reports an enemy your Thorns kills during its own attack as dying before it acted (its hit still lands) (logs and error reports only).
- The coverage check: the card scan read the owner of the game's template cards, which fails, so Wrest, Cho Firm, Ki Chant and Florescence were reported as unchecked; Ki Hop's and Wrest's draws at an Impaled target, and exhausts that pick cards by kind (Florescence's Shoot cards, Growth's Sadness), are now recognized; Yummy Cookie (it only changes its icon when copied) is no longer reported as a new relic with fight hooks (logs and error reports only).

### Spire QoL 0.31.33
#### Fixed
- Wuppy: while your pet lives it takes the attacks aimed at you, so Incoming Damage, the Death Skull and the forecast leave them out (your Thorns doesn't react to them).
- Stretch boosts only the first play of a replayed block card.
- Nail does nothing to an enemy that isn't Impaled, and a shot with no arrow applies nothing: their Weak no longer lowers the intents in the prediction.
- The play check: Vigor and Gigantification used up by your attack, and Tender taking Strength and Dexterity per card, are no longer reported.

### Spire QoL 0.31.32
#### Fixed
- Cards that gain block more than once (Cho Limbs, Cho Firm, Second Wind) had their block split across the gains in the simulator instead of each gain counting in full.
- Cho Barbs' Thorns counts (a temporary Thorns power gives real Thorns until the end of the enemy turn).
- Serrated Arrows and Wah Hammer: hits after the one that knocks your last arrow out of an enemy no longer get their bonus (Impaled is gone).
- Rain Shot's damage to every other enemy counts toward lethal.
- Vital Spark: playing a Tainted card raises the enemies' attacks on you (Incoming Damage, intents after the play).
- Galvanic's damage to you comes off your block in the prediction after the play.
- Lagavulin Matriarch: any damage through her block wakes her stunned (a proc's too), so she doesn't attack that turn.
- Damage procs after a single-target card (Violent Chord after Wah Ki) still hit the other enemies, even ones the card could have killed had it been aimed at them.
- The play check: Free Card being used up and the costs it lowered going back up, Mummified Hand's free card (it never flashes), Ki Hop's and Wrest's draws at the enemy actually targeted, a proc that fires as the play ends the fight, and Hardened Shell capping proc damage are no longer reported.

### Spire QoL 0.31.31
#### Fixed
- The Fool: the play check no longer reports a shot Impaling its target or spending Aim, an Impaled enemy losing its arrow to your hits, or a block card spending Stretch.
- Cards created, exhausted and discarded by the Fool's, tarot and event cards are counted (Mourning Blow turning into a Sadness, Jest, Sorrowful Strike, Brighten Up, Vitriol, Rummage, Self Deprecate, Blot Out the Sky, Florescence and The Shot, Growth, Ki Chant's discards and its shuffle when your draw pile is short, The Devil, The Hierophant, The Lovers, The Sun, Mighty Shield, Mighty Weapon).

### Spire QoL 0.31.30
#### Added
- The Fool (game v0.113.0 beta): tabs for Violent Chord (damage to every enemy) and Song Path (block) on your first Wah / Cho this turn, Lullaby (block) on the card that completes Wah, Cho and Ki, Motif and Lost Lute on your first melodies, Conductor's Baton on your third melody, Explosive Arrows on shots with an arrow to shoot, and Twine (block) and Yah (energy) on cards that knock your arrows loose. Ki Verse's replays show as a double-play tab.
- Obsidian Vice's end-of-turn damage counts toward lethal and the Death Skull.
#### Fixed
- The Fool: a Shoot card with no arrow to shoot was counted as dealing its damage (it does nothing); Nail was counted against enemies that aren't Impaled; Wah Blast's second hit, Cho Limbs' and Cho Firm's second block, and Aim on arrow attacks weren't counted.
- The Fool and tarot cards: draws and discards counted for the shuffle warning (Deep Stretch, Encore, Joy, Rummage, Steady Cadence, Wah Cho Ki, Ki Hop and Wrest on Impaled enemies, The High Priestess, The Sun, The Hermit, Wheel of Fortune).

### Main Saves 1.0.0
#### Added
- New mod: keeps using your normal profiles while mods are installed, instead of the game's separate modded profiles.

### Spire QoL 0.31.29
#### Fixed
- Game v0.113.0 (beta): multi-hit attacks whose hit count moved to a new card value (Fight Me, Gunk Up, Sovereign Blade, Spite, Celestial Might, Conflagration, Exterminate, Peck, Ricochet, Seven Stars, Sword Boomerang) counted one hit in lethal and proc tabs. Hits are read from the card's hit count on both game versions.
- Thumbscrew (v0.113.0): its extra hit on multi-hit attacks counts toward lethal and proc tabs.
#### Changed
- Coverage reviewed for game v0.113.0: every new relic, power, card and enchantment with combat hooks has a reviewed entry; arrow, extra-turn and damage-redirect hooks are checked.

### Spire QoL 0.31.28
#### Fixed
- The game could freeze with Shatter in hand and many orbs against several enemies (every orb's two evokes were explored at once; ten Lightning orbs against four enemies never finished).
- Multiplayer: Beacon of Hope with Juggernaut on several players could stall the game or run out of memory (each shared block gain's Juggernaut hit multiplied the outcomes). Every simulation step now has a fixed work limit; past it, nothing is claimed as guaranteed and damage to you is the worst case, as with too many random outcomes.

### Spire QoL 0.31.27
#### Added
- Teammate Incoming Damage (multiplayer): hovering a teammate shows what they'll take at end of turn, after their block, the same sum as yours, from what you can see (not the cards in their hand).
- Parrying Shield tab: on a card that makes it fire at end of turn, crossed on a card that stops it (Orichalcum no longer arming, Burns, Thorns).
#### Fixed
- Multiplayer: a teammate's Cloak Clasp, Ripple Basin and Parrying Shield count for them (their block, and Parrying Shield's damage toward lethal and the Death Skull).

### Spire QoL 0.31.26
#### Changed
- Multiplayer checks (logs and error reports): the state after your play now includes each teammate's block and HP; a play whose choice let a teammate's action run has its before/after checks logged instead of reported; cards aimed at a teammate or every player are flagged by the coverage check until the simulator models them.

### Spire QoL 0.31.25
#### Changed
- Cards played quickly, before the previous card finished: tabs, Incoming Damage and the Death Skull show the board as it is again, instead of running your queued plays first. The proc check now checks every play against a prediction made as it begins to resolve, so quick plays are fully checked (logs and error reports).

### Spire QoL 0.31.24
#### Fixed
- A card played while others were still resolving: its tabs ran only the plays ahead of it (it counted itself), and the proc check now compares a play with the tabs it had when you played it (a queued card is recomputed in your hand until it starts, so the check used to compare later tabs).

### Spire QoL 0.31.23
#### Changed
- Cards played quickly, before the previous card finished: tabs, Incoming Damage and the Death Skull now describe the state once everything already played has resolved (your queued plays run first in the prediction), instead of the half-finished board. A queued card with random targets is treated like any random outcome. Those plays are now checked by the proc audit too.
#### Fixed
- Sacrifice and Bone Shards kill your Osty in the simulator, so the attacks he'd have taken count against you (Incoming Damage, lethal and wake tabs).
- The proc check no longer reports Osty's HP from a summon (Bodyguard) as unexplained, treats a play as stale when a potion or a teammate's play resolved after its tabs were shown, and its combat summary counts the plays checked after plays still resolving (logs and error reports only).

### Spire QoL 0.31.22
#### Added
- Setting: Multiplayer predictions (experimental, on). Off: teammates are left out of every prediction.
#### Changed
- Error reports from multiplayer fights have their own per-session budget, so a co-op session can't use up the reports a single-player fight would send (logs and error reports only).

### Spire QoL 0.31.21
#### Changed
- Multiplayer: teammates are simulated as full players: their block and HP, each enemy hit on every player with that player's own amount, their Thorns and Flame Barrier (which can kill an attacker before it finishes its hits on you), and Beacon of Hope sharing block with you at end of turn. Incoming Damage and the Death Skull account for them. Single-player results are unchanged (checked by a test of 600 single-player fights).
- The forecast check compares each teammate's HP lost too (logs and error reports only).

### Spire QoL 0.31.20
#### Changed
- Error reports say how many players were in the fight and their characters, so multiplayer reports can be told apart (logs and error reports only).
- Coverage: reviewed for multiplayer. Covered and Intercept are read correctly through the game's damage math; a teammate's Beacon of Hope giving you block at end of turn is a known gap (Incoming Damage reads high).

### Spire QoL 0.31.19
#### Changed
- Faster outcome simulations: branches share what they don't change, and a fight with too many random outcomes stops exploring them sooner (a branch-heavy single-player hand is about 2.5 times faster; four Defects with 40 Lightning orbs went from 47 ms to 2.4 ms per card).

### Spire QoL 0.31.18
#### Added
- Death Skull: during your turn, a skull beside an enemy's HP when it dies before acting if you end your turn now, with the chance when a roll decides it (Death chance setting).
- Decisions, Decisions: while you choose the Skill it plays three times, each Skill's tabs show those three free plays (procs, Shuffle Warning, kills, a 3× replay tab), and the proc check compares the plays against them.
- Multiplayer: the simulator counts teammates' end-of-turn effects on enemies from what's on screen (their orbs, Hailstorm, The Bomb, Stone Calendar, Consuming Shadow), so an enemy a teammate's orbs finish no longer counts as attacking you.
#### Fixed
- Multiplayer: hovering a teammate no longer moves Incoming Damage and Relic Counters off your character.
- Orbit and Pael's Tears tabs don't show for auto-played cards (no energy is spent); Pael's Eye's doesn't either (auto-plays don't count for it).

### Spire QoL 0.31.17
#### Fixed
- The simulator counts Feel No Pain and Flame Barrier played this turn (their block on exhaust and damage back at enemies), and Colossus halving Vulnerable enemies' attacks (when you play it, or apply Vulnerable while you have it). This changes Incoming Damage and the lethal, Imbalanced and wake predictions after those cards.
- The proc check no longer reports an X-cost card's cost changing when you spend energy (Whirlwind) (logs and error reports only).

### Spire QoL 0.31.16
#### Added
- Update Notice: a test build (a version that isn't released, or built with uncommitted changes) shows its version, commit, build time and the newest release on the main menu instead.

### Spire QoL 0.31.15
#### Changed
- Update Notice: shows "Spire QoL up to date!" (muted grey) when GitHub confirms you're on the newest version.

### Spire QoL 0.31.14
#### Added
- Update Notice: on the main menu, a note above "MODDED (n)" says how many Spire QoL versions behind you are, when a newer one is on GitHub; click it to open the releases page. Checked once each time you reach the main menu (switch: `update-notice`).

### Spire QoL 0.31.13
#### Added
- Thunder: a tab with its damage on cards that evoke a Lightning orb, and the simulator counts it (kills, the enemy turn).
#### Fixed
- Iron Club's and Game Piece's draws account for cards Calamity adds to your hand first (a full hand stops them).
- The proc check no longer reports Artifact blocking Dark Shackles (logs and error reports only).

### Spire QoL 0.31.12
#### Fixed
- The simulator channels orbs for characters without orb slots (the game gives them a slot on their first channel); it dropped those orbs, so a channeled Lightning or Frost didn't count toward kills, block or Incoming Damage.
- Draw counts stop when you run out of cards in both piles (Shuffle Warning, draw procs).
#### Changed
- The proc check reports plays that drew or channeled fewer cards or orbs than predicted (logs and error reports only).

### Spire QoL 0.31.11
#### Fixed
- FTL only counts its draw while you've played fewer than 3 cards this turn (Shuffle Warning, draw procs).
- Reboot's shuffle counts for shuffle procs (Biiig Hug's Soot).
- The simulator models orb slots gained and lost: Bulk Up drops your back orb (it isn't evoked), and Capacitor and Modded make room so a later channel doesn't evoke. This changes the lethal, Incoming Damage, Imbalanced and wake predictions after those cards.
- The proc check no longer reports Reboot's shuffle, Dampen coming off when the Magi Knight dies (and your cards upgrading back), or keyword changes that are part of a card's upgrade (logs and error reports only). The card scan reports cards that shuffle your discard pile or change your orb slots and aren't counted.

### Spire QoL 0.31.10
#### Changed
- Relic Counters: Metronome's row goes away once it has fired this fight (and Brilliant Scarf's once it has fired this turn), as the game's own counter does.
#### Fixed
- The proc check no longer reports Dark Shackles' (and other temporary Strength, Dexterity and Focus cards') stat change as unexplained (logs and error reports only).

### Spire QoL 0.31.9
#### Changed
- The coverage check's card scan also checks cards that forge or transform cards, and checks each card's upgraded version too (logs and error reports only).

### Spire QoL 0.31.8
#### Fixed
- Incoming Damage and the lethal, Imbalanced and wake tabs count the block an enemy's Thorns takes from you when your card's attack hits it (before each hit).

### Spire QoL 0.31.7
#### Fixed
- The proc check no longer reports a card made free for the turn (Splash) going back to its cost after you play it (logs and error reports only).
- The outcome audit counts an enemy's hits through block only up to the hit that kills it, so the Waterfall Giant coming back with Steam Eruption no longer reports an extra hit (logs and error reports only).

### Spire QoL 0.31.6
#### Fixed
- The proc check no longer reports less damage or block than predicted when the play ends the fight: the game stops logging from the hit that ends it (Dualcast's second evoke killing the last enemy) (logs and error reports only).
- The proc check no longer reports Flutter going down when your attack gets through as unexplained; the state after each play compares it with the simulator's prediction instead (logs and error reports only).

### Spire QoL 0.31.5
#### Fixed
- An un-upgraded Spinner no longer counts as channelling a Glass orb when played (only Spinner+ does; its power channels at the start of your turn), so its predicted front-orb evoke, kills and orb tabs are gone.
- Chill counts one Frost per enemy it can hit, not one, for orb evokes, kills and Metronome.

### Spire QoL 0.31.4
#### Fixed
- Cards that Forge (Big Bang, Bulwark, Conqueror, Refine Blade, Seeking Edge, The Smith...) count the Sovereign Blade they create when you don't have one, for the Pillar of Creation, Arsenal and Regalite tabs.
- The proc check no longer reports the cards that Begone, Charge, Guards, Seance, Compact and Primal Force transform as unexplained created cards (logs and error reports only).

### Spire QoL 0.31.3
#### Fixed
- Tabs and predictions for Hyperbeam and other cards that change your Focus now account for your orbs' new values.
- Uppercut, Putrefy, Shockwave and Malaise count as applying Weak and Vulnerable (for Unsettling Lamp, Vicious, Sleight of Flesh and the simulator's intents).
- Modded's draw counts for the Shuffle Warning; Scrape's discards, Voltaic's Lightning, and Fisticuffs' and Entrench's block count in the simulator and procs.
- The proc check compared cards that return to your hand (Feral) against the prediction made after the play; it now uses the one from when the play started. It no longer compares the state after a play that ends the fight, or reports false coverage problems (two classes sharing a name, rule names, relic properties) (logs and error reports only).

### Spire QoL 0.31.2
#### Changed
- When one of the checks itself fails (the proc check, coverage check), the error is reported instead of only logged.

### Spire QoL 0.31.1
#### Fixed
- The lethal and wake tabs count The Boot: your attack hits that get through always lose the enemy at least its minimum.

### Spire QoL 0.31.0
#### Changed
- The proc check accounts for everything a play changes: energy, stars, gold, HP, max HP, your cards (pile, cost, upgrades, keywords, afflictions, enchantments) and relic counters. A change nothing in the play explains is reported with the relics, powers or cards that could have caused it (logs and error reports only).
- The coverage check confirms every relic that can affect a fight has a tab, a tracker row or a reviewed reason, and reports one that doesn't (including relics new in a game update).
- Random draws and auto-played cards no longer exempt a play from these checks.

### Spire QoL 0.30.0
#### Added
- Coverage check (on by default, logs and error reports only): every game mechanic that can act during a fight is listed with how the mod handles it; a mechanic the mod hasn't reviewed, one that's new in a game update, or a card whose code does something the mod doesn't count is reported the first time it shows up in your fight. The settings are checked to cover every tab, tracker row and feature.
#### Changed
- The proc check also reports powers that went down or away during a play with nothing to explain it.
- The outcome simulator knows Concoct's poison, Monarch's Gaze lowering enemy attacks, and the orbs Storm and Trash to Treasure channel (including the front orb they evoke when your slots are full).
#### Removed
- The Intent Forecast feature, which did nothing yet (it's still planned).

### Spire QoL 0.29.0
#### Changed
- The outcome simulator knows cards that change enemy Strength (Piercing Wail, Dark Shackles, Enfeebling Touch, Crush Under, Mangle, Dying Star, Shared Fate, Resonance, Fight Me), Bouncing Flask's random poison, and enemies reacting to an ally's death (Ravenous is stunned, Crab Rage hits harder and blocks), so Incoming Damage and the lethal and Imbalanced tabs account for them.
- Calculated Gamble's draws count (Shuffle Warning and draw procs), including the shuffle its discards make possible; Biiig Hug's Soot counts as a created status.

### Spire QoL 0.28.0
#### Changed
- Incoming Damage, lethal and the other simulator tabs know what being hit does to enemies: Burrowed keeps its block and is stunned when it breaks, Flutter, Plow and Shriek stun, The Gambit dies to an attack getting through, Slippery loses at most 1 HP per hit. A stunned enemy no longer counts as attacking you.
- The Burrowed, Flutter, Plow, Shriek, The Gambit, Slippery, Hand Drill, Juggernaut, Sneaky and Enrage tabs come from the outcome simulator, so procs, orbs, random targets and your end of turn count, and each rule lives in one place.
- The state check after each play also compares whether enemies are stunned (logs and error reports only).
#### Fixed
- The lethal tab could promise a kill on a Slippery enemy (its HP loss per hit is capped at 1).

### Spire QoL 0.27.0
#### Changed
- Kill tabs (Gremlin Horn; crossed for Infested, Steam Eruption, Surprise, Crab Rage, Ravenous) and the Curl Up and Skittish tabs come from the outcome simulator: random hits, orb evokes and procs count, and a random hit that might miss shows the warning without promising the reward.
- The proc audit attributes everything to the game's own card-play action (history entries, relic and power flashes, shuffles), instead of splitting the history between plays by guesswork; potions and ending the turn no longer mix into a play. Shuffles are counted by observing the game's shuffle call (logs and error reports only).
- A game update that renames something a rule reads is logged and reported instead of silently falling back.

### Spire QoL 0.26.0
#### Added
- Biiig Hug tab (crossed) on cards whose draws cause a shuffle: it puts a Soot into your draw pile.
#### Changed
- Shuffle Warning and every draw-based tab count the draws a play sets off, not just the card's own: Dark Embrace per card exhausted (Burning Pact with Dark Embrace), Joss Paper, Game Piece, Iron Club, Vicious, Centennial Puzzle. Draws stop at a full hand, and No Draw or Fiddle blocks them.
- The lethal, Imbalanced and wake tabs account for Envenom's poison, Snecko Skull, extra poison ticks, Weak and Enrage changing an enemy's attack, and Curl Up, Sneaky and Skittish block.
- Card outcome simulations run in parallel across CPU cores (the frame still waits for them, so tabs appear on time), and the forecast reruns only when the game state changes.
- Proc and forecast checks are stricter: shuffles, the state each play leaves (checked against the simulator's prediction), and whether one set of random targets explains a whole enemy turn (logs and error reports only).
#### Fixed
- Card simulations could be reused after an enemy's attack changed (Weak, Strength) or a power or relic value changed, leaving lethal, Imbalanced and wake tabs computed from the old state.
- Newly channelled Plasma orbs had no values in the simulator.

### Spire QoL 0.25.1
#### Changed
- Forecast and outcome reports carry the simulator's exact start state, so a report can be replayed offline as a test. The game log gets one line per enemy turn comparing the simulator's prediction with what happened for each enemy (logs and error reports only).

### Spire QoL 0.25.0
#### Added
- Outcome audit (logs and error reports only): after each enemy turn, the simulator's predictions are checked enemy by enemy against what happened: deaths before acting (this checks the lethal tab), HP and hits through block at the end of your turn, and Imbalanced full blocks. Only outcomes no random branch allows are reported.
#### Fixed
- Simulator: poison ticks on a stunned enemy too, so one poisoned to death while stunned counts as dead before acting.

### Spire QoL 0.24.1
#### Fixed
- Glass orbs in the simulator: only the orb's base value decays (by 1 each time its passive fires, not below 0); Focus adds on top, so a decayed Glass orb still deals your Focus every turn. Before, the Focus-included value decayed, so a long-lived Glass orb's damage was underestimated with Focus.

### Spire QoL 0.24.0
#### Added
- **Lethal tab** (skull): on cards that kill an enemy for certain before it acts, counting the card's hits, orbs it evokes, procs it sets off, and everything your end of turn does (Juggernaut from Plating or Orichalcum block, orb passives, poison...). Stone Armor with Juggernaut and the Juggernaut card with Orichalcum show it. Switchable in the settings menu.
#### Changed
- New outcome simulator behind Incoming Damage and the lethal, Imbalanced and wake tabs: your end of turn and the enemy turn played out in the game's order, after each card. Random targets are explored as branches instead of being left out, so a result that's the same whatever the target counts (two Lightning orbs and two enemies they each kill: no damage incoming). Incoming Damage shows the worst branch for you; good outcomes (lethal, Imbalanced) need every branch, warnings (waking an enemy) need only one. Simulations are cached and get a small time budget per frame, so they never stall the game.
- Proc audit: a card played while the previous one was still resolving isn't checked (its tabs couldn't see that play's effects).

### Spire QoL 0.23.21
#### Fixed
- Proc audit false alarm (logs and error reports only): a potion's effects (the card a Power Potion adds, Lucky Tonic's Buffer) were blamed on the card played before or after it. The game records a potion after its effects, so the split between plays now ends before them.

### Spire QoL 0.23.20
#### Fixed
- Incoming Damage counts Juggernaut damage from your end-of-turn block (Plating, Frost orbs, Orichalcum, Cloak Clasp, Ripple Basin, Feel No Pain): with one enemy, a kill means it doesn't attack. Wake and kill tabs use it too.

### Spire QoL 0.23.19
#### Fixed
- Proc audit: tabs switched off in settings were invisible to the audit, so their procs would have been reported as missing tabs. It now checks against every prediction.
#### Changed
- Proc audit reports carry the full window (every history entry, numbered, with relic and power flashes at their positions and the window boundaries), what the card itself was expected to do, tabs hidden by settings, and how the split between plays was chosen. Orbs are listed with their values and slot capacity.

### Spire QoL 0.23.18
#### Fixed
- Kusarigama, Letter Opener and other random or all-enemy damage procs: no tab when the card kills every enemy (a reviving enemy keeps the fight going, but there's nothing to hit).
- Proc audit false alarms (logs and error reports only): two 0-cost plays in a row now split their effects by fitting both cards together, so one card's after-play effects (Feral returning it, Game Piece's draw, an exhaust) aren't blamed on the next. Intangible capping a hit isn't reported as a missing tab.

### Spire QoL 0.23.17
#### Fixed
- Juggernaut counts block from Frost orbs the card evokes (channelling into full slots, Dualcast...). The Imbalanced tab counts that block toward fully blocking a hit.
#### Changed
- Audits don't report an effect when the combat history shows a random roll caused it in a multi-enemy fight (a random-target proc or Lightning evoke hitting or killing an enemy). Everything else in those fights, including the rest of the same play, is still checked.

### Spire QoL 0.23.16
#### Fixed
- Incoming Damage counts your Glass orbs' end-of-turn damage to every enemy (an enemy it kills doesn't attack).
- Shriek tab counts damage from orbs the card evokes.
- Proc audit false alarms (logs and error reports only), found in a Defect run:
  - End-of-turn effects (orb passives, Plating, Ethereal exhausts) were blamed on the last card played; its check now ends when you end your turn.
  - Block from Frost orbs a card evokes (channelling into full slots, Dualcast) was reported as unexplained.
  - Hard to Kill and Hardened Shell capping a hit were reported as missing tabs.
  - Enemies applying powers to each other (Heist) were blamed on your card.
- Forecast audit: HP lost lower than forecast isn't reported when random-target end-of-turn damage was left out on purpose.

### Spire QoL 0.23.15
#### Added
- Feral: a tab on 0-cost Attacks while Feral has charges left this turn (the card returns to your hand).

### Spire QoL 0.23.14
#### Fixed
- Unsettling Lamp: no tab when Artifact would block the debuff (the lamp isn't used up then). It shows when some enemy you could debuff has fewer Artifact charges than the debuffs the card applies.

### Spire QoL 0.23.13
#### Fixed
- Asleep / Slumber tabs (waking an enemy) now count everything that reaches the enemy by the end of your turn: the card's hits, orbs it evokes, damage procs it sets off (Kusarigama...) and your end-of-turn damage (Lightning orbs...). A Strike that strips enough block for your end-of-turn Lightning to get through now shows it wakes the enemy.

### Spire QoL 0.23.12
#### Added
- Imbalanced (Bowlbug): a tab on the card whose block takes you to fully blocking the enemy's first hit, which stuns it (or knocks the Bowlbug off balance). Only the card that crosses the line gets it.

### Spire QoL 0.23.11
#### Fixed
- Kill tabs (an enemy's death effect, Gremlin Horn...) now count damage from orbs the card evokes: channelling into full orb slots, Dualcast, Quadcast, Multicast, Shatter. Before, only the card's attack counted, so a Zap that evokes a lethal Glass orb had no tab.

### Spire QoL 0.23.10
#### Fixed
- Proc audit false alarms (logs and error reports only; nothing on screen changes):
  - Relics and powers that fired in an earlier fight (Horn Cleat, Happy Flower, Lantern...) were reported as firing with no tab (a 0.23.9 regression).
  - The first card of a turn costing 0 (Snecko Eye) picked up start-of-turn effects, or missed its own Spirit of Ash block.
  - A potion used between plays (Lucky Tonic's Buffer) was blamed on the card before it.
- Error reports are grouped by cause, so a new cause no longer reopens an unrelated report.

### Spire QoL 0.23.9
#### Fixed
- Proc audit false alarms (logs and error reports only; nothing on screen changes):
  - A play that started a few frames after you released the card (the first card of a turn, while start-of-turn effects run) was checked with no tabs, so a correct Tuning Fork tab was reported as missing.
  - Effects that fire just before a play (Spirit of Ash on an Ethereal card, Intimidating Helmet, Pen Nib...) were blamed on the card played before it.
#### Changed
- Proc audit reports include every play this turn so far (tabs and result), the game state just before the play (relic counters, powers, hand with tabs, enemies), the timing between releasing the card and the play starting, and the history range checked.

### Spire QoL 0.23.8
#### Changed
- Relic Counters: with Osty out (Necrobinder), the tray sits right of Osty's HP bar instead of yours, so it doesn't cover Osty. Only at the default placement; a tray you've moved stays where you put it.
- Card tabs: the replay tab's `2×` is bigger and fills the tab.

### Spire QoL 0.23.7
#### Fixed
- Card tabs stay on a card while you hold it to play it (they used to disappear as soon as you grabbed it).
#### Changed
- Card tabs: the icon sits a little lower again.

### Spire QoL 0.23.6
#### Fixed
- Proc audit false alarms (logs and error reports only; nothing on screen changes):
  - Cards played in quick succession: the next card's block was blamed on the previous card.
  - Cards that apply their own powers without a power value (Borrowed Time, Spirit of Ash, Blight Strike's Doom, Invoke) were reported as "unexplained powers".
  - Thorns expected damage even when you attacked a different enemy without Thorns.
  - Catastrophe's auto-played (random) cards were checked as if they were predictable.

### Spire QoL 0.23.5
#### Changed
- Card tabs: the icon (and its number) sits a little lower, centered in the visible part of the tab instead of hugging its top edge.

### Spire QoL 0.23.4
#### Added
- Pael's Legion: a tab on cards that gain block while it's off cooldown (that card gets double block), like Vambrace.
- Incoming Damage counts Consuming Shadow: evoked Frost orbs add block, evoked Dark and Glass orbs hit enemies before they act (so a kill stops their attack).
#### Fixed
- Attacks that hit several times without a Repeat value (Twin Strike, Whirlwind and other X-cost attacks, Finisher, Flechettes, Fiend Fire, Dismantle on a Vulnerable enemy...) were counted as one hit, so kill, block-break and per-hit tabs (Thorns, Slumber) could be missing or low. Spite now counts its extra hit only after you lost HP this turn.

### Spire QoL 0.23.3
#### Fixed
- Mummified Hand's tab only shows on a Power when another card in your hand still costs energy or stars. Before, every Power got it, even when there was nothing left to make free.

### Spire QoL 0.23.2
#### Added
- Settings menu: a **Reset defaults** button (click twice). It resets features, options, card tabs and tracker rows, and keeps hotkeys, widget positions and the error-reporting choice.
#### Changed
- Settings menu: the game's own cursor everywhere (no hand cursor on checkboxes and buttons), and the discard pile icon next to Shuffle Warning (also on the Card tabs page outside combat).

### Spire QoL 0.23.1
#### Removed
- The "can't be played" tab and card dimming (Chains of Binding, Ringing, Smog, Velvet Choker). The game already crosses out the cost of every such card, so the red slash now only ever means "playing this might be bad for you".

### Spire QoL 0.23.0
#### Added
- **Settings menu** (F10, or the "Spire QoL settings" button on the Mods screen and the pause menu): every feature, option, on-card tab and tracker row in one place. Relics and powers are listed with their game icon and name, what their card tab marks and shows, and what their tracker row counts, with a checkbox for each, All on / All off per column, search, and an "only what's in this fight" filter. Changes apply immediately, including turning whole features on and off. Esc closes it; game hotkeys are blocked while it's open.
#### Changed
- `Relics` now only controls the Relic Counters tray; relic card tabs have their own switches (`Tabs` `proc:<Relic>`). Relics you had hidden keep their tabs hidden (migrated once).
- Turn timers (Horn Cleat, Candelabra, Happy Flower...) are switched on per relic instead of all at once; `ShowTurnTimers` is migrated and removed.
- Error reporting can be switched on and off while the game runs.

### Spire QoL 0.22.1
#### Changed
- **Error reporting is live:** this build includes the Sentry DSN, so crashes and audit mismatches are reported (setting `ReportErrors`, on by default; see README "Error reporting").

### Spire QoL 0.22.0
#### Added
- **Error reporting** (`ReportErrors`, on by default): crashes and audit mismatches are sent to the mod's Sentry project with the game state at that moment (combat, player, powers, relics, enemies, hand with tabs and play facts, recent combat history and mod log). No personal data. Each problem is sent at most once per session. Uses the game's own Sentry library through a separate client, so the game's reporting is untouched. *This build has no Sentry DSN yet, so reporting stays off until a release that includes one.*

### Repo
#### Added
- "Sentry issues" workflow: mirrors new Sentry issues to GitHub issues labelled `auto-report` every hour, resolves Sentry issues when their GitHub issue is closed, and reopens on regressions.

### Spire QoL 0.21.0: review pass against the three pillars
#### Added
- **Incoming Damage counts your end-of-turn damage to enemies:** Hailstorm, The Bomb, Screaming Flagon, Stone Calendar and Charon's Ashes (and, with a single enemy, Lightning orbs, Parrying Shield, Forgotten Soul) land before enemies act, so an enemy they kill no longer counts as attacking.
- **Incoming Damage applies HP-loss effects:** Tungsten Rod, Beating Remnant and Buffer, in the game's order, on every hit that reaches your HP.
- **New tags for what your attack sets off on enemies:** Thorns on an enemy (damage to you), Curl Up, Personal Hive, Asleep / Slumber (crossed); Burrowed, Flutter, Plow, Shriek, The Gambit; killing an enemy (Gremlin Horn; crossed for Infested, Steam Eruption, Surprise, Crab Rage, Ravenous); breaking block (Hand Drill).
- **New tags for losing HP from a card:** Centennial Puzzle, Self-Forming Clay, Demon Tongue, Emotion Chip, Red Skull.
- **Replay tab:** replay on the card itself (Hidden Gem, Transfigure, Sword Sage, enchantments) shows as a text tab `2×` (total plays).
- **Sovereign Blade** shows the powers buffing it: Seeking Edge, Parry, Sword Sage, and Conqueror on an enemy.
- **Pael's Eye** is a crossed tab on every card while it's armed and you haven't played a card this turn.
- **Audits:**
  - The proc audit now does a budget check: draws, exhausts, discards, created cards, orbs, summons and powers beyond what the card and its tabs explain are logged as "unexplained" (missing tags). Shortfalls against our card model are logged as `[model]` lines.
  - Proc damage is checked against an exact range per tab (each target's own modifiers), for damage to enemies and to you.
  - The forecast audit checks end-of-turn block too, and splits the history by whose turn each entry happened on (Poison at the start of your next turn no longer counts).
  - Both audits log a one-line summary at the end of each combat (checked / matched).
- `ShowTurnTimers` setting (off by default).

#### Changed
- **Relic Reminders merged into Proc Indicators:** one rule table and one audit for every tag. Relic tab settings keys are now `proc:<Relic>`.
- **Relic Counters** shows counters you push by playing. Relics that only count turns (Horn Cleat, Candelabra, Captain's Wheel, Chandelier, Sparkling Rouge, Stone Calendar, Happy Flower, Pendulum, Pollinous Core) are opt-in (`ShowTurnTimers`).
- Burning Sticks' tag marks skills that exhaust when played (not Ethereal skills at end of turn), in line with "happens when you play it".

#### Removed
- The Goopy "added Exhaust" tab: the game already prints added keywords on the card.
- The double-play tab for replay enchantments (now the `2×` replay tab).
- Pael's Tears and Pael's Eye rows in the relic tray (they're crossed tabs on cards).

### Spire QoL 0.20.0
#### Fixed
- **Tags showing random enchantment icons with a number** (seen as a Slither or Sharp tag with a "2"). Icon textures we'd cached were freed by the game (its preload cache unloads between rooms), and setting one threw an error partway through laying out a tag. That left the tag showing the enchantment it was copied from, including its number. The 0.16.0 session hit this about 47,000 times. Cached icons are now checked and reloaded, and a tag whose layout fails is hidden instead of left half-drawn.
- A per-frame error can no longer flood the game log: it's logged in full once, then as a count.

#### Added
- **Incoming Damage shows what Osty absorbs** (Necrobinder): a "− N" row with Die For You's icon, red if the enemy turn kills Osty. Osty takes the part of enemy attacks that gets through your block, up to its HP; the overkill reaches you, so your own total is correct too.
- **Procs of procs:** block from any proc counts toward Juggernaut; Storm's lightning counts toward Metronome; The Sealed Throne's stars count toward Black Hole.
- New proc sources: **Metronome** (orbs channeled), **Bone Flute** (Osty attacks), **Rupture** (cards that cost HP), **Black Hole** on star gain.
- **Audit logging** (`[SpireQoL] [audit]` in godot.log), for finding bugs:
  - Forecast audit: logs when the HP you or Osty lost on the enemy turn differs from the forecast, with the breakdown and the game's damage entries.
  - Proc audit: logs when a card play sets off something with no tab, a relic tab doesn't fire, or proc block or damage differs from the tabs.

### Spire QoL 0.19.0: proc indicators
#### Added
- **Proc Indicators** (new feature, `proc-indicators`): every power or relic that playing a card would set off right now gets a tab on that card, with the source's icon. About 70 sources, from a sweep of the game code: your powers (Afterimage, Rage, Feel No Pain, Spirit of Ash, Sleight of Flesh, Juggernaut, Storm, Envenom, Devour Life...), your relics (Intimidating Helmet, Mini Regent, Daughter of the Wind, Lost Wisp, Tingsha, Charon's Ashes...), and enemy powers that punish your plays (Enrage, Sneaky, Imitation Learning, Skittish, Galvanic...). Full list in FEATURES.md.
  - **Numbers for block, damage and summon:** e.g. Feel No Pain on True Grit shows the block you'll gain. Block uses the game's own block math.
  - **Crossed** when playing the card helps the enemy or hurts you.
  - **One step removed:** cards that exhaust or discard other cards, draw, or create cards count those too (True Grit, Second Wind, Fiend Fire, Prepared, Storm of Steel...). Corruption counts as exhausting skills.
  - Counter relics (Kunai, Shuriken, Ornamental Fan...) show only on the card that completes the count.
  - Cards that can't be played (Unplayable statuses and curses, blocked cards) get no proc tabs; cards you can't afford yet still do.
- **Per-tab settings:** `Tabs` lists every on-card tab kind (added as each first appears), with group switches `relic:*`, `proc:*`, `double-play:*`. Plus `ProcNumbers` and `ProcIndirect`.
- Incoming Damage counts **Feel No Pain block from Ethereal cards** that exhaust at end of turn.

#### Changed
- When a card has more tabs than fit across it, tabs keep their size and only the gaps shrink (overlapping if needed), so the row never spills past the card. Before, the whole row shrank.
- Galvanized is now a crossed Galvanic proc tab showing the damage you take. Permafrost is a proc tab showing its block.
- `ShowDoublePlay` and `DimBlockedCards` became `Tabs` entries (`double-play:*`, `blocked`); saved values carry over.
- Burning Sticks' reminder also marks skills under Corruption.

#### Removed
- Innate / Eternal tabs and `ShowInnateEternalBadges`: neither can change mid-combat.
- Throwing Axe's relic reminder tab, which duplicated its double-play tab.

### Spire QoL 0.18.0
#### Changed
- **Double-play tabs show the icon of what's causing the extra play** instead of always Echo Form: Burst, Duplication, One-Two Punch, Signal Boost, Tag Team, Throwing Axe, or the card's replay enchantment. A card doubled by two sources gets one tab for each.
- The mod description in the game's mod list no longer mentions Block Forecast (removed) or Intent Forecast (not built yet).

### Spire QoL 0.17.0
#### Fixed
- A tag icon could show tinted green (seen as a green Retain icon on Sovereign Blade). When a reused card node had last shown a disabled enchantment, the tag copied the game's "disabled" setting that runs the icon through the tab's green colorize shader. Tags now keep their icons untinted and have their own copy of the backdrop shader, so a disabled enchantment on the card no longer greys them.
- Tags could linger on a reused card node if its overlay was recreated; the old tag layer is now freed.

### Spire QoL 0.16.0
#### Changed
- On-card tag backdrops slide down a bit (tucked about 17% under the card) while the icon stays where it was, evening out the gap above and below the icon.

#### Fixed
- Shuffle Warning missed draw cards that weren't on its list: **Prepared**, Huddle Up, Dagger Throw, Escape Plan, Pillage, Scrawl (draws to a full hand), Compile Driver (one per orb type), Restlessness (only card in hand) and Mad Science with Wisdom.

### Spire QoL 0.15.0
#### Changed
- On-card tags sit higher: tucked 25% under the card's top edge (was 40%).
- Tag icons are 85% size and centered in the part of the tag that sticks out above the card.
- Shuffle Warning uses the **discard pile** icon instead of the draw pile icon.

#### Verified in game
- Tags render beneath the card art and above the card glow (0.14.0).

### Spire QoL 0.14.0
#### Changed
- **On-card tags draw beneath the card art but above the card's glow,** on their own layer inserted right after the glow node. They're tucked about 40% under the card's top edge, so the card covers the tucked part and only the icon end sticks out.
- **Tags are icon-only.** No more play count on Echo Form tags (covers Throwing Axe and every other double-play source), `1` on this-turn-only Retain/Sly, or damage on Galvanized.

### Spire QoL 0.13.0
#### Changed
- **On-card tags** are rotated a quarter turn, so they hang up off the card's top edge like an enchantment tab hangs off the side. Icon and number stay upright. Only a sliver overlaps the frame (was 30%, now 15%), keeping clear of the card name.

#### Removed
- **Block Forecast** widget. Incoming Damage already shows end-of-turn block, and when nothing is incoming the block total doesn't matter. Its sources are listed under Incoming Damage now.

### Spire QoL 0.12.0: one visual language for everything on a card
#### Changed
- **Every on-card indicator is now an on-card tab:** a copy of the card's enchantment tab along its top edge, with a game icon, an optional number, and a red slash for "breaks / blocked by".
  - **Shuffle Warning:** a draw-pile tab on draw cards that would reshuffle (replaces `SHUFFLE`; `KEPT` removed).
  - **Relic Reminders:** relic tabs, crossed for Art of War / Ripple Basin / Pael's Tears (replaces the separate relic icons).
  - **Pen Nib ready:** a Pen Nib tab. The violet border is removed; the tray row still flashes.
  - **Blocked cards:** still dimmed. The reason is now a crossed tab with the blocking power's or relic's icon instead of text.
  - **Galvanized:** a Galvanic power tab with the damage.
  - **Added Exhaust:** a Goopy tab. **Innate / Eternal:** Royally Approved / Tezcatara's Ember tabs.
- If a card has many tabs, the row shrinks to fit the card's width.

#### Removed
- Text badges, the separate relic-icon row, the Pen Nib border, the `KEPT` marker, and the `ShuffleHandMarkers` setting.

### Spire QoL 0.11.0
#### Changed
- **Keyword tabs** (Retain, Sly, double play) moved from the card's left edge to a centered row along its **top edge**, overlapping slightly, so they're visible in a fanned hand without hovering. Text badges and relic icons now sit just above the tabs.

### Spire QoL 0.10.0
#### Changed
- **Double play** now shows as a native-style tab with the Echo Form power icon, with the play count in the tab's number slot. It replaces the `×N` badge and the echo ripples.

#### Removed
- Echo ripples (0.8.0). They didn't render in game; the card's glow node likely has no plain texture to copy.

#### Verified
- 0.8.0 session log: no errors.
- The HP bar node reports a 0×0 box at the bar's center, which confirms why the tray drew over the bar before 0.7.0. The measured container is 250px wide.

### Spire QoL 0.9.0
#### Changed
- **Retain and Sly** now show as native-style tabs on the card's left edge, replacing the `RET` / `SLY` text badges. Each tab is a copy of the card's own enchantment tab.
  - Retain uses the Steady enchantment icon; Sly uses the Master Planner power icon.
  - A `1` in the tab means this turn only.

### Spire QoL 0.8.0
#### Added
- **Double-play indicator:** cards that will play more than once get echo ripples, copies of the card's own glow outline expanding outward and fading, inspired by Echo Form's afterimages, plus a `×2` / `×3` badge.
  - The count comes from the game's own play-count calculation, so Echo Form, Burst, Duplication, One-Two Punch, Signal Boost, Throwing Axe, Tag Team (best case across enemies) and enchantment replays are all covered.
  - Setting: `ShowDoublePlay`.

### Spire QoL 0.7.0 (feedback from fifth test)
#### Added
- **Pin picker and Attach button** on every widget while the layout is unlocked (F8):
  - A 3×3 grid chooses which corner or edge of the widget stays fixed when it grows or shrinks.
  - The button switches between following your character and staying fixed on screen.
  - Ctrl+1–9 and middle-click remain as shortcuts.

#### Changed
- Dragging a widget keeps the pin you chose. It no longer silently re-anchors to the nearest screen point, which is why picking an anchor didn't seem to work.
- Relic Counters measures the HP bar's visible container (`%HpBarContainer`). The bar node's own box stopped short, so the tray drew over the bar. It also gets 12px of padding. The measured rects are logged once per combat, for checking.

#### Fixed
- Pale Blue Dot's label said "attacks"; it counts every card played (the game's property is misleadingly named `AttacksPlayedThisTurn`).

### Spire QoL 0.6.0 (feedback from fourth test)
#### Changed
- **Floating widgets draw behind your cards in hand.** During combat they're placed inside the game's combat UI, just before the hand. They move back on top while the layout is unlocked, so you can drag them.
- **Relic Counters tray** now attaches just right of your HP bar, with its bottom edge level with the bar's bottom, so it stays clear of enemies. Your saved position for it is reset once.
- **Ethereal translucency** is skipped for cards that are only Ethereal because of Hex (the act 3 elite's Hexed affliction). Default opacity raised from 70% to 80%; a saved 0.7 is raised to 0.8 once.

#### Added
- **Ctrl+1–9** over a widget while the layout is unlocked pins it to a chosen screen anchor (numpad layout), keeping its position.

#### Verified in game
- Pael's Tears tray row and card warnings. Floating widgets hide correctly under the pause menu and deck/pile screens. No errors in the 0.5.0 session log.

### Spire QoL 0.5.0 (feedback from third test)
#### Added
- **Countdown powers in the counter tray:** Orbit, Automation, Cacophony (across turns); Panache, Pale Blue Dot (per turn); and the enemy power Withering Presence (every 6 of your cards adds a Wither), in red.
- **Pael's Tears:**
  - The counter tray shows whether you still have energy to carry into next turn.
  - Cards that would spend your last energy (including X-cost cards) get a crossed-out Pael's Tears icon.

#### Changed
- Counters longer than 12 steps (Cacophony's 33) show only the countdown number, no bar.
- Incoming Damage's attack icon now matches the incoming total's tier, using the same thresholds as enemy intents.

#### Fixed
- Incoming Damage's attack icon showed the game's missing-texture placeholder. The plain `intent_attack.tres` isn't shipped; the game uses tiered `attack/intent_attack_N` icons.
- The counter tray and other floating widgets drew over the pause menu, pile views, deck view, rewards and the map. They now hide while any of those are open.

### Spire QoL 0.4.0 (feedback from second test)
#### Changed
- **Incoming Damage** is now a stacked sum with the game's attack/defend icons: incoming, minus end-of-turn block, equals damage taken.
- **Incoming Damage placement:** now just left of the block indicator on your HP bar. If that doesn't fit on screen, it goes below the HP bar and every row of power icons (measured from the icons, so wrapped rows count). It no longer covers your powers. Your saved position for it is reset once.
- **Incoming Damage accuracy:** the enemy turn is now simulated hit by hit.
  - Enemies that Poison will kill before they act are left out.
  - Retaliation (Thorns, Flame Barrier, Reflect) that kills an attacker mid multi-hit cancels its remaining hits.
  - Exoskeleton's Hard To Kill (per-hit cap) and Skulking Colony's Hardened Shell (per-turn total cap) are both handled.
  - Doom does not stop attacks; doomed enemies still attack before dying.
- **Block Forecast** no longer lists Horn Cleat / Captain's Wheel. Their block arrives at the start of your turn, after the enemy attacks.

#### Added
- Widgets can try several attach points in order, falling back when one doesn't fit on screen.

### Spire QoL 0.3.0 (feedback from first test)
#### Changed
- **Incoming Damage** is now one line, `Incoming N · Block N · Take N`, centered under the player's HP and power icons. It follows your character. "Take" includes unblockable HP loss. Your saved position for it is reset once to the new default.
- **Block Forecast** hides while Incoming Damage is showing, since that line already includes end-of-turn block.
- **Relic Counters:** one-shot relics no longer get a tray row; their icon on the card that uses them is enough. Pael's Eye keeps its row (it has no card to mark).
- **Card Indicators:** removed the `ETH` badge; translucency alone marks Ethereal cards.

#### Removed
- **Shuffle Warning** summary box. The `SHUFFLE` / `KEPT` card badges remain.

#### Added
- Widgets can attach to a game element. Middle-click (while the layout is unlocked) toggles attached vs. pinned to the screen.

#### Verified in game
- Permafrost reminder on powers; Infection damage (Phrog Parasite) counted in Incoming Damage. Mod loads cleanly, with no errors in the log.

### Spire QoL 0.2.0 (first in-game test build, game v0.111.0)
#### Added
- **Layout system:** F8 unlocks the layout. Then drag widgets to move them, scroll to scale them, right-click to reset; they snap to the nearest of nine screen anchors. F9 hides/shows all overlays. Positions are saved to `SpireQoL.settings.cfg`.
- **Settings file** `mods/SpireQoL/SpireQoL.settings.cfg`: feature toggles, per-relic toggles, hotkeys, Ethereal opacity, flash speed.
- **Relic Counters:** a tray of tick-mark bars for counter relics (Pen Nib, Nunchaku, Tuning Fork, Iron Club, Kunai, Shuriken, Stone Calendar and more), turn-trigger relics and one-shot relics. A row flashes when the relic is about to fire. Counters that carry across turns sort first.
- **Relic Reminders:** relic icons on cards in hand. Crossed out for Art of War / Ripple Basin on attacks. Plain for Vambrace, Throwing Axe, Burning Sticks, Unsettling Lamp, Permafrost and Music Box while unused. Pulsing violet border on attacks when Pen Nib is ready.
- **Block Forecast:** end-of-turn block from Plating, Frost orbs, Orichalcum, Cloak Clasp, Ripple Basin; Horn Cleat / Captain's Wheel shown the turn before.
- **Incoming Damage:** total blockable damage (enemy intents + Burn, Decay, Infection, Toxic, Wither, Constrict, Magic Bomb, Disintegration) vs. your block plus forecast block; unblockable HP loss (Regret, Bad Luck, Beckon, Demise) listed separately.
- **Card Indicators:** Ethereal cards are translucent; badges for ETH, RET / RET·1, SLY / SLY·1, +EXH (and optional INN / ETR); cards blocked by Bound, Ringing, Smog or Velvet Choker are dimmed with the reason; Galvanized cards show their self-damage.
- **Shuffle Warning:** draws left before a reshuffle; SHUFFLE badge on draw cards that would trigger it; KEPT badge on the other hand cards while a mid-turn shuffle is possible; draw potions that would shuffle are listed.

#### Changed
- Split the planned "Combat Math" into **Block Forecast** and **Incoming Damage**. "Keyword Badges" grew into **Card Indicators**.

#### Known gaps
- No in-game settings menu yet (edit the `.cfg` file). Intent Forecast not built. No health-bar damage preview. See "Not yet" under each feature in `docs/FEATURES.md`.

### Repo
#### Changed
- Release check: a push to `main` waits up to 20 minutes for the release instead of failing when the release is published a few seconds after the push.

#### Added
- `ResetModSettingsOnInstall` (set in `Sts2.local.props`): each dev install deletes the installed settings file, so a new build starts with everything shown.
- `scripts/release.ps1`: builds each mod, zips `dist/<ModId>-<version>.zip` and publishes it as a GitHub release, with the version's changelog section as notes.
- "Release check" GitHub workflow: fails when a mod's versions disagree, the changelog lacks the version, mod code changed since the last release without a version bump, or (on main) the current version has no release with its zip.
- README starts with player install instructions.
- Shared `core/`: settings file, overlay host (frame loop, hotkeys, per-feature error isolation), movable widgets, tick bar, game-state helpers.
- Monorepo build setup that references the game's assemblies from your install and copies built mods into `<game>/mods/`.
- Docs: feature reference (`docs/FEATURES.md`), work tracker (`docs/TRACKER.md`), roadmap, and notes on how the mod loader works.
