# Changelog

All notable changes to the mods in this repo. Format: [Keep a Changelog](https://keepachangelog.com/en/1.1.0/). Versions follow [SemVer](https://semver.org/). Each mod is versioned separately; entries are grouped under the mod they affect.

Every pull request or commit that changes behavior adds a line under **Unreleased**. When a mod is released, its Unreleased entries move under a version heading with the date and the game version it was tested on.

## [Unreleased]

### Spire QoL 2.0.2
#### Added
- Red Skull: a crossed tag on a card that heals you past its threshold (half your max HP) while its Strength is on, and under a potion that does, since the heal takes the Strength back. When only some outcomes heal you past it, the tag carries the chance. Red Skull's one row under Tags by source (Relics) switches both its tags and says what each marks, on by default.
- Relic Counters: HP to activation rows for Red Skull and Meat on the Bone, the HP you still need to lose to reach their threshold (and Meat on the Bone's heal after the fight), green once you're there. Meat on the Bone's shows only while ending the fight there and healing leaves you higher than you are now.

#### Changed
- Play Preview for potions keeps what it worked out for the board, as a card's preview does: pointing at the potion again shows it at once, and a search still going when you move off finishes. It's dropped once a play changes the board, the fight ends or the potion leaves your belt.
- Multiplayer: hovering a teammate hides your own Incoming Damage while theirs shows beside them (not while you hold a card, where yours is that card's preview).
- Intent Details and Intent Forecast: the buffs and debuffs a move applies sit in the top-left corner of their intent, larger, so they no longer cover an attack's damage (a multi-hit's `9x5`).
- Prepared+ and Hidden Daggers follow each pair of cards you could discard once, not each order you could pick them in, so their previews take less work (nothing shown changes). The same goes inside the play itself, and for the cards a play draws before a pick or a discard of your hand: Calculated Gamble's and Wheel of Fortune's previews with a big hand follow a few outcomes where they followed hundreds.
- Multiplayer: Intercept's cover of a teammate is read from the game's code (nothing shown changes).
- Feral is read from the game's code: the 0-energy Attacks it sends back to your hand and its tag are as before.
- Unmovable is read from the game's code: the block it doubles is as before on the beta branch.
- Surprise is read from the game's code: the gremlins its death brings in, and its tag, are as before.
- Multiplayer: Tag Team is read from the game's code: the Attacks it plays again and the copies it takes off are as before.
- Lost Lute is read from the game's code: the cards it plays from the top of your draw pile, and its tag, are as before.
- Withering Presence is read from the game's code: the Wither it puts into your hand and its tag are as before. Multiplayer: each teammate's copy counts their own cards, and the Wither a teammate's card completes goes into their hand.
- Surrounded (Kaiser Crab) is read from the game's code: the card or potion aimed at the crab behind you, or the kill that leaves one crab, turns you as before.
- Smoggy (Living Fog) is read from the game's code: its tag on your Skills is as before.
- Impaled (the Fool's arrows) is read from the game's code: your arrows, Twine's and Yah's tags and Ki Hop's draw are as before.
- Trash to Treasure is read from the game's code: the random orbs it channels for each Status you make, and its tag, are as before.
- Hex (Spectral Knight's) is read from the game's code: its Hexed cards exhausting as your turn ends, and staying in hand once its caster dies, are as before, and Intent Details shows its Hex move's power read from the move's code.
- The play audit explains a power a play changes beside the ones its card applies by the play's own simulation (a shot's Impaled and Aim, an attack's count on Impaled, a block card's Stretch), where it named the Fool's powers; Ki Hop's draw on a replay's later plays follows your hits through Impaled as read from the game's code (nothing shown changes).
- Mayhem is read from the game's code: with it, Intent Forecast's turns after your next turn's start stay unknown, as before (the card it plays then comes after a draw the forecast leaves out).
- The play audit and the potion audit compare your HP after the play or the potion with the prediction, a play that wins the fight included.
- The play audit and the potion audit hold each creature's powers after the play or the potion to the least and the most its prediction gave over its outcomes, so a power the prediction changes by the wrong amount (a shot's Aim, Stretch) is reported, where only which powers changed was checked.
- A card made as a play wins the fight is counted in the fight's log as the game counts it (it joins no pile), and the play audit checks a winning play's created cards against the game's log.
- Pocketwatch is read from the game's code, and its crossed tag is judged on the turn's outcome: a card shows it when your turn would end past its limit of cards after it, counting the cards your turn's end plays (Stampede's), so a card within the limit can show it and one past it doesn't where ending the turn now passes the limit anyway; a card that wins the fight doesn't show it. With only some outcomes past the limit, the tag carries the chance.
- Pael's Tears is read from the game's code, and its crossed tag is judged on the turn's outcome: a card shows it when your turn would end with no energy after it where ending now leaves you some, counting what your turn's end does (a Void drawn then, with its chance); a card that wins the fight doesn't show it.
- Pael's Eye is read from the game's code, and its crossed tag is judged on the turn's outcome: a card shows it when no extra turn would come after it where ending now gives one; a card that wins the fight doesn't show it.
- A card in your piles whose own hook the predictions don't follow now makes what it changes unknown (`?`) where it acts, instead of silently nothing: a cost Midnight, Pinpoint, Stomp, Flatten, Banshee's Cry, Kingly Kick, Melancholy or Rocket Punch has changed (Simpleton's pick after it), Kingly Punch's damage grown as it's drawn (an auto-play after the draw), and Normality's and Enthralled's say on an auto-play.
- Those cards' `?` shows only where their own condition holds: Pinpoint's after your Skill (not any card), Stomp's as your Attack starts, Banshee's Cry's after your Ethereal card, Kingly Kick's and Kingly Punch's after drawing that card (not any draw), Rocket Punch's after a Status you make, Melancholy's after a death that isn't held back, Normality's on an auto-play of your own card, Flatten's after your Osty attacks (not any attack). Enthralled never stops an auto-play, so an auto-play with it in your piles is predicted again.
- Multiplayer: Beacon of Hope's shared block with Juggernaut asks in each outcome whether each player is still in the fight as it gives to them (nothing shown changes).
- Art of War and Ripple Basin: their crossed tags are judged on the turn's outcome. A card shows one when your turn would end with an Attack of yours played after it where ending now has none, counting the cards your turn's end plays: an Attack doesn't show it where Stampede or Simpleton would play one anyway as your turn ends, a card that gives you Stampede or Simpleton with an Attack in hand does (with Simpleton's chance of picking it), and a card that wins the fight doesn't.
- Art of War, Ripple Basin, Pocketwatch, Pael's Tears and Pael's Eye (every relic bonus judged on how your turn ends): where ending your turn now might lose the bonus anyway, a card that makes losing it likelier shows the crossed tag with how much likelier. With Simpleton in play, which plays your free Strike as your turn ends in half the outcomes, a Strike shows Art of War's and Ripple Basin's tags at 50%, where it showed none.
- The forecast audit holds a relic's bonus your next turn's start pays, as the forecast had it when your turn ended (paid in every outcome or in none), to the relic's flash as that turn starts.
- Chemical X is read from the game's code: its tag on your X-cost cards (energy or stars) is as before.
- Accuracy, Fasten, Strike Dummy, Fake Strike Dummy and Vitruvian Minion are read from the game's code: the damage and block they add are as before.
- A card's own hooks can be read from the game's code, as powers' and relics' are. Bread's and Amnesia's energy loss as your turn starts is read from the game's code too (nothing shown changes: Intent Forecast doesn't follow energy).
- Void is read from the game's code: the energy it takes as it's drawn is as before.
- Epic Retrieval is read from the game's code: the energy it gives for each of your arrows its hit knocks loose is as before, an upgraded one's its own.
- Regret is read from the game's code: each one in your hand counts your hand as your turn ends and costs you that much HP, as before.
- Bad Luck and Beckon are read from the game's code: the HP each one in your hand costs you as your turn ends is as before.
- Burn, Decay, Infection, Toxic and Wither are read from the game's code: the damage each one in your hand deals you as your turn ends is as before, a Wither Aeonglass made stronger its own.
- Predictions with a random card exhausted from your hand, Stampede's and Simpleton's picks, I Am Invincible from your draw pile, a card a play plays from your draw or discard pile (Uproar, Beat Down) and Intent Forecast's random moves take a little less work (nothing shown changes).
- Phantom Blades is read from the game's code: the damage it adds to your first Shiv each turn is as before.
- A bonus paid late in your turn's end (Parrying Shield's) counts as not at stake, rather than unpaid, where an earlier part of the turn's end (an orb's passive) wins the fight first and the game never gets to it. No tag shows differently today.
- A debuff a card puts on you (Panic Button's No Block, Wraith Form, The Gambit and the others) counts as a debuff for what reacts to debuffs landing, as in the game, where it counted as a buff; a Strength loss on you counts as one too (nothing shown changes today).
- A change to a power aimed at a player (Frantic Escape's Sandpit, Imitation Learning's copy) is told to what reacts before a power changes (Unsettling Lamp), with the card that made it, as in the game (nothing shown changes today).
- Session summaries count the frames during fights where the mod took longer than a frame at 165 fps (6 ms): how many, the longest run of them, which part of the mod took the time, and the fights' frame rate.
- Predictions with random targets (orbs, Juggernaut, random hits) take less work: about half the time on a busy multiplayer board of Defects (nothing shown changes).
- Predictions take less memory on every hit, random target and hook: about half as much on the simulator's test fights, a tenth less on a busy multiplayer board of Defects; and each outcome they follow holds less while no card is being played, as your turn ends and in the enemy turn, and on an orb's or Juggernaut's random hit; and on a real board with many relics two fifths less, where every hook told to each relic and power, every step of a prediction and its results made a little garbage, and a little less time (nothing shown changes).
- Predictions copy an enemy only for an outcome that changes it, and tell outcomes apart without going over enemies nothing changed: on a busy multiplayer board of Defects that is about 30% less memory and a seventh less time, and on a hand with many random outcomes a tenth less memory (nothing shown changes).
- Predictions take nearly a quarter less memory where relics and powers fire often: each outcome keeps one record of what fired where it kept two copies, and adds to it rather than copying it for each thing that fires (nothing shown changes).
- Predictions spend less time telling their outcomes apart: a tenth less on the simulator's busiest test boards, and each outcome told apart about three times faster on a board with many relics and a draw pile (nothing shown changes).
- An enemy's move that gives a temporary Strength or Dexterity power lands its Strength or Dexterity and gives it back as its owner's turn ends, as a card's does (no move does this today, so nothing shown changes).
- Expose taking its target's Artifact is read from the game's code as any card taking a power off its target (nothing shown changes).
- Juggernaut and Beacon of Hope are read from the game's code: Juggernaut's hit on a random enemy for each block gain and its tag, and Beacon of Hope's half of each block to your teammates, are as before.
- Cho Barbs' temporary Thorns is read from the game's code: its Thorns through the enemies' turn and its tag are as before.
- Predictions where you gain block take less memory: on a board with Juggernaut and Beacon of Hope, about half of what reading them from the game's code had made it, and a little less time; a block gain nothing reacts to costs nothing extra (nothing shown changes).
- The play check's preview of each enemy's next poison ticks is read from the game's code (PoisonPower's own preview: a sum over its ticks, each through the damage modifiers), where the simulator worked it out with a rule of its own (nothing shown changes).

#### Fixed
- The check of a play against the game works out each enemy's next poison tick as the game does, each tick through its damage modifiers: poisoning an Intangible enemy (each tick 1) no longer reports a mismatch (nothing shown changes).
- An Ethereal Burn, Decay, Infection, Toxic, Wither, Regret, Bad Luck or Beckon in your hand (Sculpting Strike's pick, a Hexed one) burns you as your turn ends before its exhaust sets off Feel No Pain, Charon's Ashes or Forgotten Soul, as in the game: Incoming Damage no longer counts that block against it.
- Intent Forecast: Aeonglass's next Increasing Intensity after the one it makes this turn shows its Strength without a number, where it showed this turn's amount: each one gives one more than the last.
- A card a game update adds that acts in your hand as your turn ends, whose effect there the mod doesn't read, makes the predictions with it in your piles `?` (reported once) where it would have counted for nothing. No card today: every one is read from the game's code but Doubt, Shame and Debt, which stay unfollowed.
- An Ethereal card exhausting as your turn ends that wins the fight (its Charon's Ashes or Forgotten Soul kills the last enemy) no longer stops the Burn, Decay, Regret and the rest in your hand from hurting you, as in the game: the HP you end the fight with counts them. The Ethereal cards left after that kill stay in your hand, as the game's exhaust does nothing once the fight is won.
- Accuracy or Fasten applied during a prediction (its card played, then a Shiv or a Defend later in the same prediction, such as one your turn's end plays) adds its damage or block to them; only the Accuracy and Fasten already on you counted.
- Stratagem is read from the game's code: the cards you pick from your draw pile as it shuffles go into your hand in the predictions (a full hand sends the rest to your discard pile), so what the rest of the draw finds and what your hand does as your turn ends (a Burn picked) follow your pick, each way you could pick it. They were left in the draw pile.
- A card that wins the fight no longer shows Orichalcum's, Fake Orichalcum's, Cloak Clasp's, Obsidian Vice's or Hailstorm's crossed tag: no turn's end comes then, so nothing is given up. Nor does a card after which your turn's end wins the fight before the bonus is paid (Hailstorm's damage killing the last enemy before Orichalcum's block), or one that kills you.
- Pael's Eye's crossed tag shows on your card played after a card of yours played itself this turn (Cascade's, Havoc's, Lost Lute's), as that card gives up its extra turn too (the game counts only the cards you play); it didn't show there.
- A card that plays itself (Cascade's, Havoc's, Lost Lute's, Stampede's, Simpleton's) isn't predicted to play when it's afflicted with Ringing (Ceremonial Beast's) and you've already started a play this turn, as the game keeps it from playing. With Tangled on you (Vine Shambler's), what reads your hand's costs (Mummified Hand's free card under Simpleton, Scrape's 0-cost draws) is predicted where it showed unknown, an Entangled card costing Tangled's amount more.
- A card that plays itself (Cascade's, Havoc's, Lost Lute's, Stampede's, Simpleton's) isn't predicted to play when the game keeps it from playing: a Skill afflicted with Smog (Living Fog's Smoggy puts it on your Skills as you play one, and the predictions now follow that), or one past Sloth's or Velvet Choker's limit. With Smoggy afflicting your Skills, I Am Invincible on top of your draw pile doesn't play itself as your turn ends, so its block isn't counted. Howl from Beyond plays in the outcomes where Sloth or Velvet Choker lets it and not in the others.
- Multiplayer: a teammate's shot spends their own arrow and impales with it, and their hits count their own arrows down and pull them out, back to them (their Twine's block), as in the game; their shot spent your arrow, and their hits never counted.
- A play that wins the fight still does what the game still does then: the last enemy's Explosive hits you, a Corrupted card's 2 HP and an HP cost after the attack still come off, Feed's Fatal on the last enemy still raises your max HP, and a heal of yours still heals (not Osty's). Sic 'Em's tag counts its summon on the killing hit too (it raises Osty's max HP), and Osty killed after the winning hit (Bone Shards) dies, which the play audit now checks.
- Multiplayer: what a death during an enemy's hit sets off (the creatures it brings in, a card event) now comes before that hit reaches the next player, as in the game: a teammate hit after your Thorns kills an Infested Phrog Parasite as the last enemy (on the main branch) finds the fight still going, so their Self-Forming Clay and the like react.
- An attack on every enemy that kills them all ends the fight as the game does, before what its hits set off: Sic 'Em summons nothing more for it, Monarch's Gaze and Mighty Wings give nothing, a Vulnerable it would land draws nothing for Vicious. A last enemy whose death brings creatures in (Infested Phrog Parasite, Gremlin Merc, Axebot) keeps the fight going through its killing hit, so what that hit sets off (Mighty Wings' Strength, Sic 'Em's summon) counts.
- A hit that kills you, or takes you to 0 before Fairy in a Bottle or Lizard Tail saves you, no longer sets off what reacts to the damage you take, as in the game: Flame Barrier and Reflect don't hit back on it, Centennial Puzzle doesn't draw.
- Your Thorns, Flame Barrier or Reflect killing an Infested Phrog Parasite or a Gremlin Merc during its own attack, as the last enemy, keeps the fight going with the creatures its death brings in, as in the game: the prediction took the fight as won. What a death in the enemies' turn sets off now comes before the next enemy moves.
- What a death or a hit in the enemies' turn sets off now comes inside the move, before its next hit or step, as in the game: the creatures a death adds join before what the rest of that move adds. An enemy your attack on every enemy kills reacts to its death (Crab Rage's block) once the attack's damage is over, after what its targets' hits back set off (your Inferno's hit for an enemy's Thorns), as in the game.
- Multiplayer: a hit back's kill during an enemy's hit that has already killed a player is told before that player's death, as in the game, so their Compost still gives the living its energy. Dead while a teammate lives, you get no Beacon of Hope block in Incoming Damage.
- Multiplayer: a teammate who covers you (Intercept) or guards you (Tank) and dies in the enemies' turn takes the cover with them, so Incoming Damage counts the hits after their death on you in full (it kept you covered). Intercept and Tank going also take back the cover they gave, as the game does.
- Multiplayer: a player who dies while another lives is out of the fight in the predictions, as in the game: their powers come off (Covered off a covered teammate takes them off your Intercept, and your Intercept with the last), their relics and cards stop reacting, their Osty dies with them. Your Thorns no longer hits back an enemy that attacks after your death, and an attack of yours stops hitting once an enemy's Thorns kills you.
- Multiplayer: an enemy's hits after a player's death land on the living players only, as in the game, so what reacts to a hit no longer counts one on the dead (Suck's Strength for each hit that got HP through). Your Incoming Damage on a turn you die shows what it did.
- Osty's attacks stop hitting once an enemy's Thorns kills him, as in the game: the hits after his death no longer count in the enemy's HP in the previews of an Osty attack with more than one hit.
- Fairy in a Bottle and Lizard Tail heal you once the damage that took you to 0 is over and its death is told as held back, as in the game: what reacts to your HP in between finds you at 0 (Red Skull acts as you reach 0, then again as the heal takes you past its threshold).
- Unmovable: a teammate's counts their own card plays that gained block (it doubled every one of theirs), and on the main branch each block gain counts, as the game counts them there (a card gaining block twice is two).
- Thrash's random exhaust is each Attack of your hand it could take, by its chance: an Ethereal Attack it exhausts no longer exhausts again as your turn ends in Incoming Damage (Feel No Pain's block).
- A card made into your hand during a play is taken as the card it is by the same play's exhaust, discard or pick from your hand, where the prediction knows what the made card is: an Ethereal one exhausted no longer exhausts again as your turn ends, and Burning Sticks' copy of it shows where it showed `?`.
- Incoming Damage while you hold a card with a pick inside it: an outcome's lines (what each source deals, your block) come from a way of picking that makes it as likely as its chance shows, not from whichever branch the picks' shares made heaviest.
- Second Wind and Flak Cannon take the cards of your hand they exhaust as the cards they are: an Ethereal card they exhaust no longer exhausts again as your turn ends (Feel No Pain's block), and a Burn Flak Cannon takes no longer burns you in Incoming Damage. With Burning Sticks unused, Second Wind's, Optimism's, Flak Cannon's and The Hermit's previews show its copy where a Skill is exhausted and none where it isn't, instead of `?`. The Hermit follows each card you could pick, a Curse exhausted or any other card discarded into your discard pile as it is.
- Incoming Damage while you hold a card with a pick inside it (Glimmer, Thinking Ahead, Acrobatics, Wish and the others whose preview follows each card you could pick): the most likely outcome is the one some way of picking makes likeliest, so two picks that each make an outcome certain show the worse one (more ways of picking leading to the kinder outcome made it look likelier, as if your pick were a roll). The hover's "N more" chance is a range over your picks too.
- Burning Sticks copies the card True Grit or Cinder exhausts at random only in the rolls that hit a Skill, with its chance (True Grit's copy was certain, Cinder's never), an Ethereal Skill exhausting as your turn ends (it never did), and Fiend Fire's, Stoke's and The Devil's exhausts only where your hand holds a Skill. Where the card exhausted isn't known (Second Wind, Optimism, Pael's Eye's exhaust, The Hermit) its copy shows `?` instead of a guess. True Grit's and Cinder's random exhaust can also hit the Ethereal card, Burn or Drum of Battle in your hand, each by its chance (a plain card was taken for them).
- Burning Sticks copies the card a Burning Pact, True Grit+, Brand or Cleanse exhausts only where you'd pick a Skill: the preview showed its copy whatever you picked (the exhausted card was taken as the card played).
- Cards you discard from your hand (Survivor, Acrobatics, Calculated Gamble) go to your discard pile in the predictions, so a draw later in the play that shuffles it in can draw them (it shuffled in a discard pile without them).
- Your pick inside a play is followed as each card it could be, where what follows reads it: Transfigure's, Touch of Insanity's and Liquid Memories' previews with Stampede, Simpleton, The Fool or Mummified Hand this turn, a pick into your hand from your draw or discard pile among cards that differ (Wish, Hologram, Secret Technique and the others), Wah Ki's and Cosmic Indifference's with I Am Invincible in your discard pile, and Thinking Ahead's and Glimmer's with it in your hand or a hand of cards the prediction follows (Burns, Ethereal cards, Stampede's and Simpleton's picks) show what each way of picking gives instead of `?`: a tag every way sets off, a warning some way could, and a chance as a range from the least to the most a pick gives. Liquid Memories' card is free as it joins your hand in the prediction.
- A pick of yours inside a play no longer takes a plain card for you where a card the prediction follows could be picked instead: Glimmer, Thinking Ahead and Photon Cut with a plain card and a Burn, an Ethereal card or a card Stampede could play in your hand, Wah Ki and Cosmic Indifference with such a card in your discard pile, and Wish, Hologram and the other picks into your hand with one among the cards you could take show what each way of picking gives (it showed the plain card's outcome as certain). A replayed Thinking Ahead's second pick (Burst, Echo Form) is no longer offered the card the first put back, and a pick after a card auto-played inside the play still counts the cards the play drew (both showed `?`).
- Acrobatics, Survivor, Prepared, Dagger Throw, Hidden Daggers, Burning Pact, Brand, Scavenge, True Grit+ and Cleanse follow each card you could discard or exhaust: a Burn discarded no longer burns you, an Ethereal card exhausted no longer exhausts again as your turn ends, Drum of Battle exhausted gives its energy, and a Sly card discarded plays itself (it was left out of the preview). With only such cards to pick from, their previews show each outcome instead of `?`.
- The play and potion audits hold a play with a pick of yours inside it to the cards you picked (Transfigure, Touch of Insanity, Liquid Memories, Wah Ki, Thinking Ahead and the others whose prediction follows each card you could pick): a relic or power only some picks set off is no longer reported as firing with no tag when yours did, nor a state after the play only another pick gives matched to it.
- Glimmer, Thinking Ahead and Photon Cut follow each card you could put back on top of your draw pile, the cards they just drew among them, where it changes what happens (I Am Invincible put back plays itself as your turn ends; a Burn put back no longer burns you): their previews with I Am Invincible in your hand or draw pile, or a hand of only such cards, show each outcome instead of `?`.
- Enlightenment, Bullet Time and Expect a Fight change the cost of the cards in your hand in the prediction too, so Simpleton's cheapest card at the turn's end is picked at the new costs. Transfigure's, Touch of Insanity's and Liquid Memories' cost change on the card you pick show `?` where Simpleton or Mummified Hand would pick from your hand this turn (they were predicted at the old costs). Snecko Oil's rolled costs are followed with their exact chances: Simpleton's pick of the cheapest card and Mummified Hand's pick show each outcome with its chance. A second Simpleton pick after one that read the rolls still shows `?`.
- Unceasing Top draws in the prediction after a potion you use with your hand empty, as the game checks your hand after every potion too (it drew only after a card).
- Intent Forecast: Crimson Mantle and Inferno take 1 more HP at your next turn's start for each one played (a first one played this turn was forecast to take none).
- Soldier's Stew's preview shows its outcome (it showed `?`): its Strikes play once more, so Stampede or Simpleton auto-playing one this turn plays it twice. Hidden Gem's and Transfigure's replays on another card are followed too, and Monologue's Strength on the power it applies.
- Colorless, Attack, Skill and Power Potion, Discovery, Quasar and Splash: the card you pick counts as one you may skip taking, so a prediction that depends on your hand's size afterwards (Regret, a draw into a full hand) shows `?` instead of counting it as certain.
- Rest Preview in multiplayer: your sum sits beside your character when you sit right of the fire (it showed off to the side, above it), and hovering a teammate there finds them.
- Intent Details and Intent Forecast in multiplayer: a buff an enemy's move gives it shows the amount it lands with, scaled for the players in the fight (Thieving Hopper's Flutter showed 5 and landed 12; Plating, Artifact, Regen and the others that scale).
- Error reports from a card's or an enemy's prediction that failed name where in the prediction it failed (they named only the line that passed the failure on).
- The play audit no longer reports Legion of Bone in multiplayer as making fewer summons than predicted: it summons each player once, and the prediction is counted the same way.
- The Shuffle tag showed a blank tab, without its discard-pile icon, in every fight after the game unloaded the art it was taken from.
- Wah Ki (and Cosmic Indifference) put the card you pick from your discard pile on top of your draw pile, so a draw after it draws that card: the Shuffle tag no longer says that draw shuffles your discard pile in when your draw pile is empty.
- Glimmer, Thinking Ahead and Photon Cut put the card you pick from your hand on top of your draw pile, so a draw after it draws that card (the card replayed by Burst or Echo Form): the preview no longer shuffles your discard pile in, or draws nothing, as if the card had left your piles.
- Intent Forecast: Fossil Stalker's Suck gives it Strength for each hit of its attack that gets through, so its next attack is forecast with it (18, not 12).
- Mourning Blow that wins the fight no longer counts itself back in your hand: the game moves no card once the fight is over.
- The play audit no longer reports the Wither Withering Presence makes as an unexplained created card.
- Multiplayer: after you die with a teammate alive, the forecast audit waits for the enemy turn to end before checking your teammate (it checked at your death, before the enemy's later hits on them), and no longer reports your death again on the turns after it; the potion audit no longer reports what a teammate did while you chose a card (Colorless Potion); the forecast audit no longer reports the Strength an enemy's own power gives it during its move (Suck) as a power its intent didn't show.
- Punch of Joy's preview shows what it does instead of `?`: it counts the Sadness in your hand it turns into Joy.
- Mourning Blow and Particle Wall go back into your hand once played, and Shining Strike onto your draw pile's top, as their own code sends them: the preview counted them discarded.
- Intent Forecast: the Two-Tailed Rat's next intent shows Call for Backup the turn it becomes possible, not a turn late: the chances of its moves are read from its code and worked out after its move counts down its wait, and a rat rolling after another that may call for backup counts that roll.
- Incoming Damage and Intent Forecast follow what an enemy's move does to itself, as its code does it: Knowledge Demon's and Waterfall Giant's heals, Gas Bomb and Waterfall Giant dying after their attack (the fight ends there when they were the last), Fat Gremlin and Thieving Hopper fleeing (gone from the forecast's later turns), Owl Magistrate's Soar and Waterfall Giant's Steam Eruption taken away; and any enemy's heal is worked out up to its max HP instead of shown as `?`.
- Intent Forecast: after a Two-Tailed Rat calls for backup, the rats' next intents are forecast (they ended there): the rat it brings in joins in the next free slot and waits its two turns, and every rat's count of calls goes up, as the game's code does it.
- Multi-Cast that kills the last enemy partway through no longer predicts its orb gone: the game stops evoking once the fight is over, so the orb stays.
- Multi-Cast and other orb evokes on an Axebot with Stock: its next Axebot joins as the evoke kills it, so the evokes after it hit the new one (180 damage, not 90).
- Withering Presence's Wither no longer gives Pillar of Creation's block: the game makes it with no creator, so it isn't a card you created.
- Black Hole no longer hits for a star card another card auto-plays (Beat Down's), which spends no stars.
- Cosmic Indifference and Photon Cut: a card you put on top of your draw pile could be I Am Invincible, which plays itself from there as your turn ends; the preview shows `?` when one is where the pick takes from, instead of leaving its block out.
- The play audit no longer reports the cards Purity exhausts as unexplained.
- The play audit no longer reports your Vigor spent when a skill's discard sets off an attack you picked (Hidden Daggers discarding a Sly Ricochet, which plays itself).
- Incoming Damage and Intent Forecast follow Decimillipede's segments as their code does: one killed while another lives stays in the fight dead, its move its dead one, and one dead with its Reattach intent comes back in the enemy turn while another segment lives.
- Intent Forecast: a Bowlbug Rock stunned after your block took its Headbutt whole is forecast to follow its next Headbutt with another, not with Dizzy: its stunned turn clears its off balance, as its code does.
- Incoming Damage and Intent Forecast: an enemy move that sets its HP lower, or its max HP below its HP, no longer makes the rest of the enemy turn `?`. Red Skull checks your HP on any creature's HP change, as the game does (a hit on an enemy, a kill, a heal), not only on your own losses and heals.
- The play audit no longer expects a flash from Necro Mastery as Osty loses HP: the game shows none.
- Intent Forecast: the Test Subject's Multi Claw after a Multi Claw hits once more, as the game's does (8×4 then 8×5, where the forecast said 8×4 both times).
- Intent Details and Intent Forecast: the buffs and debuffs in an intent's corner sit a little lower, clear of the number of the intent above them in the forecast's column.
- Proc Tags and the turn forecast work again from the board when an enemy's or your power changes only what it keeps to itself (Curl Up's card it waits on, a power's once-a-turn flag), where they kept the result from before.
- The play audit no longer expects Skittish to flash when it gains its block: the game shows no flash for it.
- Incoming Damage and Intent Forecast: Fossil Stalker's Suck counts the hit that kills an Osty as one that got through (it gave no Strength for it), so its next attack is forecast with it.
- Intent Forecast: a Tough Egg's hatch takes every power but Minion and Impaled off it, as the game's does, so a Weak or Vulnerable you put on the egg is gone from the hatchling's later attacks.
- Queen: a card that kills her Torch Head Amalgam while her next move is Burn Bright for Me is followed as her code does it: she switches to Enrage, so the enemy turn after the play gives her 2 Strength (not Burn Bright's block), and what her later moves ask knows the Amalgam is dead.
- A temporary Strength or Dexterity gain on you or a teammate counts in the predictions for the rest of the turn: Setup Strike's Strength raises its replay's hit (Echo Form, Burst) and the Attacks your turn's end plays, and Flex Potion, Speed Potion, Anticipate, Feeding Frenzy, Coordinate and Fade count too, where they counted nothing.
- An enemy you Piercing Wail (or Dark Shackles, Crush Under, Dying Star, Enfeebling Touch, Mangle, Shackling Potion, Monarch's Gaze) gets its Strength back as the enemies' turn ends in the predictions too, as in the game, and the prediction keeps the temporary power the game puts on it (the play audit's powers after the play).
- Unsettling Lamp is read from the game's code: Poison from Envenom (or any debuff a power or relic of yours applies during your card's play) no longer uses the Lamp up, isn't doubled and shows no Lamp tag on that card; the Lamp waits for the next card whose own debuff it doubles. A debuff the Lamp's card then puts on you is doubled too, as in the game.
- Snecko Eye (Confused) and Slither: a card you draw during a prediction gets its random cost, 0 to 3, as in the game, where it kept the cost it had in your draw pile. Scrape keeps a card drawn under Confused a quarter of the time (it always discarded one that cost energy), and Simpleton's cheapest card and Mummified Hand's pick count each cost the drawn card could have, by its chance.
- Free-card tags: a cost the free card hides that a roll could have changed while it showed 0 shows `?` instead of the rolled cost: Snecko Oil drunk under Unrelenting's free Attack (or Pounce's, Synthesis', or Brilliant Scarf's free card), a card it drew and rolled among them, and a card Mummified Hand or Bookmark could have made cheaper unseen. A cost the game's rules set while it was hidden (Enlightenment's 1, Bullet Time's 0) still shows. What your turn's end does once the free card is spent (Simpleton's cheapest card, Mummified Hand's pick) shows `?` where it would read such a cost, instead of the cost the game hides.
- Drum of Battle: as it's exhausted, it asks how many times it would be played right now and gives its energy that many times, as in the game: with Burst or Duplication pending, exhausting Drum of Battle uses one up and gives its energy twice; Echo Form adds one while it has a card left this turn; a Spiral or Glam enchantment on it adds its replays (it gave its energy once and used nothing up). A double-played card that exhausts it is still one exhaust. Exhausted by its own Exhaust after it's played, with a replaying enchantment, the prediction is `?` (the play may have used Glam up). How many times it gives its energy is read from Drum of Battle's own code (its loop's start, step and test each), so a game update that changes it is followed, or shows `?` until the mod reads the new way.
- Wah Hammer played twice (Echo Form, Burst, an enchantment's replay) at an enemy whose last arrow its first hit knocks out: its second hit is no longer doubled, as in the game (Impaled is gone by then). Its doubling is read from Wah Hammer's own code and asked on each hit. With Wah Hammer in your piles, a card made at random (Calamity's) or known only by your pick shows `?` only at an Impaled target, where Wah Hammer could double it, and is predicted as dealt at any other.
- A card whose own hooks the simulator reads only in part (one of its own values an upgrade can change, or its copy's own facts) makes a prediction with it in your piles `?` instead of leaving its hooks out (none in the current game).
- Cho Limbs and Coda: their own lower cost after a melody (Cho Limbs 2 less once you played a Wah or a Ki this turn, Coda 2 less for each melody) is read from their code, so Simpleton's pick and Mummified Hand's free card with either in your piles are predicted where they were `?` for every card in your hand.
- Make It So, Right Hand Hand and Whistling Arrows are read from the game's code: each copy brings itself back to your hand as its own hook runs in the play's prediction, as in the game. A play that wins the fight shows no return tag (nothing comes back then), a Make It So the play draws into your hand doesn't count as coming back too, a card played twice brings each back on the play that does it, a return only some outcomes or targets give shows no tag or the aim marker, and the cards that come back are in your hand from then on, for a draw later in the play and your turn's end. Two of them coming back at once into a hand with room for fewer come back in the order the game tells your cards (your hand, your draw pile from the top, your discard pile from the first card put there, your exhaust pile), whichever card they are; only two different copies in your draw pile (its order is hidden) are `?`.
- Covering Fire: a shot at an enemy that's already dead (a card played again after its first play killed it) gives no block, as in the game, where the predictions gave it.
- Whistling Arrows: a card that shoots more than once no longer shows `?` when a later shot finds your hand full after an earlier one brought a copy back. Which copy comes back first is unknown only among the copies one shot brings back, as in the game, where each shot's copies all come back before the next shot.
- Howl from Beyond is read from the game's code: a copy a play exhausts from your hand (Fiend Fire's) now plays itself as your turn ends in the predictions, where only the ones already in your exhaust pile did. Once one of them wins the fight the rest no longer play (they were counted as played), and each one that plays goes to your discard pile, for a draw or a reshuffle later in the forecast. One that an upgrade of your hand could have upgraded before it's exhausted shows `?` when it plays (its upgraded damage isn't read). Multiplayer: a teammate's copy that plays is out of their exhaust pile for their next turn's end.
- Axebot: a prediction where the next Axebot is killed too (a play that kills both, or a death as the enemies' turn starts) brings in the last Axebot as the game does while the next one's Stock lasts, where it had that one bring in no other.
- Knife Trap and Eidolon: the cards they play from your exhaust pile no longer count as joining your hand, for what reads your hand size later in the play or as your turn ends.
- Osty and Wuppy: a power on them that keeps a number of its own (none the game gives them does) makes the prediction `?`, where the number was dropped, and their powers' own values are read as yours are, where their defaults were used.
- Multiplayer: a player already dead while a teammate plays on is out of the fight in the predictions, as in the game: their relics and powers no longer act (Ripple Basin's block at the turn's end).
- A play that kills the Test Subject no longer reads as winning the fight: Adaptable is read from the game's code, so the Test Subject waits dead for its Respawn and the rest of the play still happens in the predictions (a draw, block or exhaust after the kill, Iron Club's draw).
- Juggernaut's hit goes through the enemy's damage modifiers, as in the game: on an Intangible enemy it deals 1, where the predictions dealt its whole amount.
- Multiplayer: playing Beacon of Hope shares the block you gain later that turn (your end-of-turn Plating, Orichalcum or Frost) with your teammates in the predictions, where only a Beacon of Hope you already had did.
- Cho Barbs: the Thorns it gives goes as the enemies' turn ends, as in the game, so the projected turns after your next one (Intent Forecast) no longer keep it or show `?` for it.
- Multiplayer: while you're dead and a teammate plays on, Incoming Damage shows nothing, and a dead player takes no hits in the predictions, as in the game (the enemies hit only the living), so nothing reacts to hits on them. A death Fairy in a Bottle or Lizard Tail is about to save still shows the turn.
- Beetle Juice: the potion preview counts Shrink's 30% off the enemy's attack, and Intent Forecast follows Shrink wearing off on the turns after your next one, where it showed `?` (Shrink is read from the game's code).
- The forecast audit with you dead in multiplayer: your death during the enemy turn is checked once that turn is over, with the enemies' later hits on your teammate in it, and a turn you spent dead is checked on your teammates and the enemies only.
- The event check reads Touch of Orobas's swap of your starter relic as a relic lost as well as one gained, where it reported the loss as unread.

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
